# C2 suburbs, Enhanced houses, block floor and yard dressing

**ACTIVE PLAN** (written 2026-12-13). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

C5's Enhanced city replaces each original block model with a script-built look-alike in two to four
near variants, floors the blocks over the painted ground and stands low dressing in the yards. This
plan gives C2's residential districts the same treatment: the 27 `resbuild` house models that the
`resblock1` to `resblock6` clutter templates stand (wave A), then a suburb block floor and yard
dressing under them (wave B). The runtime (`CityModels`, `CityGround`, `CityDressing`) reads its
data from a per-chapter folder, so the plan is content and generators, with runtime changes only
where C2 breaks an assumption the C5 work made.

Out of scope: the studio lots (`filmblock1` to `filmblock5`, `filmbuild01` to `filmbuild09`), the
parking lots (`parklot1`, `parklot2`, the `c_studebaker` models) and street traffic. The plan draws
no `backlog` issue. It rests on a reading of file headers, the extracted C2 template table and one
grep; nothing was measured or flown, so every Evidence line below is capped accordingly.

## Milestone goal

- Under Enhanced, every `resbuild` house in C2 draws as a look-alike model with two to four near
  variants and a far box, and the original mesh keeps its collision.
- The residential blocks carry a suburb floor (lawns, driveways, yards) in place of the flat paint
  between the streets.
- Fences, hedges, sheds, cars and trees stand in the yards the floor lays out, with palms where C5
  stands its city tree.
- C2 under Original graphics is unchanged.

**Only the `resblock` districts change.** The studio lots and parking lots keep the original's
models and paint, so the plan has one house style to author and one block layout to solve.

## Decisions (2026-12-13)

| # | Question | Decision |
|---|---|---|
| 1 | Which comes first, houses or ground? | **Houses first (wave A), floor and dressing second (wave B)**, the original gives the 27 houses no variants, so the models deliver most of the visible variety alone |
| 2 | Are the studio lots in scope? | **No**, `filmblock1` sits on a 64 x 128 m quad (`docs/org/clutter.md:104`), which the floor's 256 m tile frame does not cover |
| 3 | Are the parking lots in scope? | **No**, left out of a first pass |
| 4 | Does C2 get street traffic? | **No**, `CityTraffic` is a separate feature |
| 6 | The first floor painted dense tree canopies into the image. How many trees, and how are they drawn? | **Few trees, and none painted: "its a dry area with not as many trees", the 2D canopy shows only farther away and a 3D tree near**. The floor keeps `tree` cells in its layouts, and B13 stands a tree there whose far mesh is the flat canopy |
| 7 | Do the streets keep the original paint, as C5's do? | **No, "replace the streets textures too with markings"**: a floor set can opt in to covering its street bands, and C2's floor paints asphalt with period markings. C5 keeps its paint |
| 8 | A4's porch roofs reach 1.3 m and its awnings 0.9 m outside the original collision hull, and walls in shade read darker and warmer than the original. Change either? | **No**, the overhang is accepted, and the shaded walls are the Enhanced lighting's tuning |
| 9 | Each house kind has one fixed roof colour, as in the original, and a street shows a uniform row of roofs. Keep the original's colour per kind? | **No, "roll the roof colors freely"**: each placed house rolls its roof from a wider palette by its seed (B16). The repetition was a limit of the original's time and the roofs are no gameplay element |
| 10 | Flooring the strip polygons also floors a C5 dock block with authored factory halls, where the bare floor lays park lots and trees against them, as it already does on 82 shipped C5 polygons. Keep the paint under authored buildings, keep dressing out of their footprints, or leave the look? | **Leave as shipped.** The strip fix is taken and the two Enhanced C5 goldens are re-pinned. Keeping the paint would turn downtown back to dark paint. |
| 5 | B11 found the residential paints repeat every 128 m and the floor's frame is 256 m. Stop wave B or change the runtime? | **Add a tile size read from the layout (B15)**, apart from the size C2 fits the frame better than C5 does; C5 stays unchanged |

## ⚠ Read this before implementing anything

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | none | Nothing here is traced. |
| **Direction sound, magnitude a judgement call** | none | Nothing here is measured. |
| **Leads only, no mechanism yet** | A1 to A5, B11 to B14 | Budget for investigation. A1 and B11 are the surveys that turn the rest into facts, and B11 may end in a disproof of the floor's fit. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

Read from `extracted/C2/zrdr/templates.zrd.json` and `extracted/interp.json`:

- C2 registers the residential templates `resblock1` to `resblock6` (`AddClutterTemplates` lines in
  `interp.json`), beside `filmblock1` to `filmblock5`, `parklot1`, `parklot2` and the terrain
  templates.
- The template table has 50 entries. `resbuild01.flt` to `resbuild27.flt` are 27 of them, each with
  `scale_range [1.0, 1.0]`, `far_fade_range [[300, 400], [350, 450]]` and **no `substitute` list**.
  C5's `cb` models carry substitutes (`cb00a` to `cb00b`, `cb01a` to `cb01d`), which is where C5's
  a/b/c/d hull files come from.
- `docs/formats/clutter.md:127` gives the C2 row `filmblock1-5, resblock1-6, parklot1-2 | 10,346 |
  36,406`. The columns are "3D decorations placed" and "sprites placed". The 10,346 split as
  10,094 `resbuild` houses, 176 `c_studebaker` cars and 76 `filmbuild` buildings; per template,
  `resblock1` 5,729 houses on 337 tiles, `resblock2` 3,402 on 243, `resblock3` 218 on 36 to 37,
  `resblock4` 392 on 49, `resblock5` 123 on 25 and `resblock6` 230 on 45 to 47
  (`analysis/city-hulls/FINDINGS.md`, "C2 placements").

Read from the runtime:

- `CSVM/src/Mech3/CityModels.cs` reads `data/city_models/<chapter>/<model>.glb.bin`; a hull file
  holds a far box and the near variants of one building model.
- `CityGround.Load` reads `<CityModels.Root>/<CHAPTER>/ground_layout.json` and the floor folder's
  `index.json`; no layout or no image gives null and the world builds as before
  (`docs/architecture/Mech3.md`, the `CityGround.cs` entry).
- `CSVM/src/Mech3/CityDressing.cs` holds one `KindTable` of `gd_` kinds and a `Tree` constant
  `"citytree"`.
- A grep for a `C5` literal in the non-comment lines of `CSVM/src/Mech3/City*.cs`,
  `CSVM/src/Launch/*.cs` and `CSVM/src/Session/*.cs` finds none. `CSVM/data/city_models/` holds only
  a `C5` chapter folder.
- The C5 generators are `CSVM/data/city_models/c5.py` (863 lines), `c5_ground.py` (985),
  `c5_ground_dressing.py` (344), over the shared `city_atlas.py` (657) and `city_blender.py` (794).
  `c5.py`'s header names its inputs: `analysis/city-hulls/tiers.py` for a hull's profile and
  `census.py` for its mean unlit colour. `c5_ground.py` reads only `C5/ground_layout.json`, written
  by `analysis/c5-ground/export_layout.py`.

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

### Wave A, houses

1. ☑ Survey the 27 `resbuild` houses: hull profiles, colours, placement counts
2. ☑ House facade families in the atlas
3. ☑ `c2.py`: a far box and one near model per house
4. ☑ Near variants per house
5. ☐ Look and cost check of the houses on C2

### Wave B, floor and dressing

11. ❌ Survey the residential paints and export C2's `ground_layout.json`
12. ☑ `c2_ground.py`: the suburb block floor
13. ☑ Yard dressing on the suburb floor, with palms
14. ☐ Look and cost check of the finished suburbs, and their test coverage
16. ☑ Roof colours rolled per placed house from a wider palette
17. ☑ Detailed yard trees on the Appalachian hero builder
18. ☑ The turned residential polygons are floored
19. ☑ The strip polygons are floored
15. ☑ A tile size per layout in the floor, its shader and the dressing, and C2's `ground_layout.json`

## Dependency and parallelism notes

A1 blocks A2 to A4, which read its numbers. A2 → A3 → A4 is a chain: all three touch the atlas and
the hull files. A5 closes wave A. B15 blocks B12 and B13 (it replaces B11 as their gate and runs beside wave A in its own worktree,
since both build C#). B11 blocks B12 and B13, and B12 → B13 is a chain, since the
dressing reads the layouts the floor generator writes. B11 reads game data only and can run beside
wave A. B14 closes the plan. Wave B can be dropped after B11 if the survey disproves the floor's
fit, and wave A still stands alone.

---

# Wave A, houses

## A1 ☑ Survey the 27 `resbuild` houses: hull profiles, colours, placement counts

**Landed.** `analysis/city-hulls/FINDINGS.md` holds a "C2 house hull census" section after the C5
one: per house its footprint, eave and ridge, roof shape and pitch, `tiers.py` PROFILE, wall and
roof textures, colour and placements per template, plus the two compound houses' geometry, the
texture families and the runtime answers below. `census.py --chapter C2` and
`tiers.py --chapter=C2` measure C2; with no argument both print C5's output unchanged.

- **Evidence (confidence: traced to data).** Every house is one mesh, square to its frame (TURN 0),
  base at y = 0, no further mesh, no substitute. Roofs: hipped 01 to 06, 20, 21; gabled 07 to 12,
  15, 16, 18, 22 to 24, 26, 27 (GABLES=True, their end walls reach the ridge in the wall texture);
  flat 13, 14 (L plans of two rectangles), 25. A stack of rectangles holds 25 of the 27; **only
  `resbuild17` (a T of two gables) and `resbuild19` (an L of hips) need BANDS builders**, which
  contradicts this item's trap: a hip or a gable is a slope band to a ridge segment, as C5's
  `cb10a` profile already uses.
- **Colour.** C5's unlit cut (luma at or below 90) keeps only `houseside1`'s window glass (3 % of
  its texels) and nothing of the cream and buff tiles, since C2 is a daylight chapter with no
  painted lit window. The findings give each house's every-texel area mean instead.
- **Placements.** 10,094 houses; the most placed is `resbuild11` at 917, so by C5's rule every
  house takes two near variants (three for `resbuild11` with `resbuild22` if summed by shape,
  1,254).
- **A4's TODO.** The near variant is `seed % count` from the stamped point's hash
  (`Clutter.cs:991`, `Clutter.cs:1411`, `CityModels.cs:154-164`); it needs no `substitute` list.
- **A3's TODO, by reading.** Nothing found stops `data/city_models/C2/` loading:
  `WorldSession.cs:240` passes the chapter, `CityModels.For` reads `<root>/C2/<model>.glb.bin`
  (`CityModels.cs:169-183`), a missing atlas draws the flat grade (`CityModels.cs:409-417`). A3's
  one-file run still confirms it.
- **For A2.** The roof palette `Roofs`, `TileRoofFamily` and the window light rules are shader
  constants shared with C5 (`CityModels.cs:97`, `:117-125`, `:46`, `:106-112`), so a C2 tile roof
  rolls C5's weathered colours unless A2 changes them.

**Original approach (kept for reference).**

**Goal.** A findings file gives, for each of the 27 houses, the measured numbers a hull entry needs
(profile, mean unlit colour, turn, roof shape) and how often the house is placed.

**Evidence (confidence: lead-only).** `c5.py`'s header says each hull entry holds measured numbers
only and names `analysis/city-hulls/tiers.py` and `census.py` as their source, with a placement
count rule for the variant count (`analysis/city-hulls/FINDINGS.md` "Variants"). This session read
the header, not the analysis scripts. Both scripts existed and were written for C5 alone; they now
take a chapter argument.

**Approach.** Run the C5 hull analysis on C2's `resbuild` models, extending the scripts by a chapter
argument if they need one. Record the results beside the C5 findings. Note every house whose roof a
stack of rectangles cannot hold, since `c5.py` needs a `BANDS` builder for those.

**Model recommendation.** Not needed; the item is closed.

**Verify.** `py -I analysis/city-hulls/census.py --chapter C2 --log <C2 game log>` reproduces the
findings' table, and the C5 run without `--chapter` matches its earlier output byte for byte.

**⚠ Traps.** C5's buildings are flat-roofed stacks. Houses are mostly pitched roofs, so expect most
of the 27 to need `hip_band` or gable handling where C5 needed it for a few.

## A2 ☑ House facade families in the atlas

**Landed.** `city_atlas.py` holds a second sheet, `SUBURB`, which `c2.py` selects with
`city_atlas.use` before it paints `C2/facade.png.bin` and `C2/facade_ids.png.bin` in C5's layout.
C5's files regenerate with the same bytes apart from the Blender exporter's version string in
each hull's `asset.generator`.

- **Families, from A1's texture census.** 0, 1 and 2 are one pale stucco wall (four window rows
  each, tinted per family) under a terracotta, a cream and a buff tile roof; 3 is a buff shopfront
  under the grey-green flat roof. `resbuild25`, the flat stucco house, takes family 0's wall and
  family 3's roof cell through a per-face family. The metal cell is cream trim.
- **Grade target.** Each family's wall and roof luma stands 1.08 times its original texture's
  every-texel mean (`SUBURB_LIFT`), and a house's grade puts the far box's mean on A1's
  every-texel RGB. The grades come out between 0.73 and 0.94.
- **Roofs.** All four families stand below `CityModels.TileRoofFamily`, so the shader's rolled
  palette never reaches a C2 roof and each keeps its atlas colour. This needs no code.
- **Windows.** The sheet writes no glass weight into the ids (`LIT = False`), which stops the
  single windows. The far points did not read the ids, so `CityModels` now reads whether a
  folder's ids hold any glass (`HasGlass`) and gives a folder without it `LookCode(lit: false)`,
  the lit text with the wall's window light cut out. C5's shader text is the same string as
  before.
- **The atlas is per chapter folder** (`CityModels.LoadFacade(folder)`), and the second atlas
  costs one more shader variant, used by C2 alone.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** The facade atlas carries the wall, roof and trim families the C2 houses need, graded to
the colours A1 measured.

**Evidence (confidence: lead-only).** `CityModels.cs` describes the atlas as rows of cells per
family (facade rows, a roof, a metal) laid out by `city_atlas.py`, and `c5.py` names the C5
families STONE, BRICK, WARM, STEEL, STONE_TILE and BRICK_TILE. Which families the houses' original
textures belong to is unknown.

**Approach.** Add the families to `city_atlas.py` and write a C2 atlas (`C2/facade.png.bin`,
`C2/facade_ids.png.bin`) the way C5's is written.

**Model recommendation.** Not needed; the item is closed.

**Verify.** `CityModelsTests` (the look without window light, `HasGlass`), the `city-buildings`
suite, and the two C5 Enhanced golden poses rendered through `RunProbe.ps1` against their pins.

**⚠ Traps.** `CityModels` lights windows per building from the ids texture (lit share, lit floors).
A house at C2's daylight should not read as a lit office block; check what the window rules do in a
day chapter before authoring window ids.

## A3 ☑ `c2.py`: a far box and one near model per house

**Landed.** `CSVM/data/city_models/c2.py` writes `C2/resbuild01.glb.bin` to `resbuild27.glb.bin`,
each a far box and one near model (`near0`), from A1's numbers. The `C2/` folder loads with no
runtime change: an Enhanced C2 run logs 27 `city model ... 1 near variant(s)` lines and
`city models: 51 kind(s) with a hull (drawn)`, and the 252 solid stamps still drawing their
original are the studio buildings and parked cars.

- **Heights.** A wall is built on the atlas's 4 m floor and scaled to its measured eave, so a
  house with a 2.4 m or 3 m eave shows whole windows, as the original stretches one wall texture.
  `resbuild10` (eave 1.43 m) keeps the atlas scale and shows a windowless wall.
- **The far box** is the measured profile: `city_blender`'s slope with gable ends as walls for the
  25 one-rectangle houses, and `c2.py`'s `roof` builder for `resbuild17` (two crossing gables) and
  `resbuild19` (an L outline under hips).
- **The near model** keeps the box's walls and replaces the roof with one that falls 0.28 m past
  the walls over a cream fascia and reaches 0.35 m past a gable end, and adds a stucco chimney, a
  dark attic vent on each gable end, and a door on a step at a wall pier. The three flat-roofed
  kinds take `city_blender`'s parapets and roof dressing.
- **A4 slots in** as further entries of the list `build` returns; the runtime picks by
  `seed % count`.
- **Not done.** Which wall faces the street is not known to the generator, so the door stands on
  one of the two longer walls by a hash of the house's name. The shopfronts carry no awning.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** Under Enhanced, every `resbuild` house in C2 draws its far box at range and one near model
inside the 3D Scenery band, standing where the original stands.

**Evidence (confidence: lead-only).** `CityModels` reads `data/city_models/<chapter>/<model>.glb.bin`
and found no `C5` literal in its non-comment lines, so a `C2` folder of hull files named after the
`resbuild` models should load with no runtime change. This is a reading of the header and a grep,
not a run.

**Approach.** Write `CSVM/data/city_models/c2.py` beside `c5.py`, on `city_blender.py`'s
conventions, one HULLS entry per house from A1's numbers. Generate with
`.\scripts\MakeVegetationModel.ps1 -Folder city_models -Species c2 -NoRender`, the command `c5.py`
names for itself. Leave `SceneBuilder.cs:1177`'s `filmblock` special case alone.

**Model recommendation.** Not needed; the item is closed.

**Verify.** `--freecam --chapter=C2 --det --graphics=enhanced` through `RunProbe.ps1` with a
`--poses=` file over the residential blocks, each pose also at `--graphics=original`; the `c2-city`
golden pose at Original against its pin.

**⚠ Traps.** The `resbuild` fades are 300 to 400 m against the C5 blocks' 200 to 300 m, so the far
box is on screen over a longer band. Every `.glb.bin` under `CSVM/` needs no `.uid` sidecar, but a
new `.cs` does (`CheckUidSidecars.ps1`).

## A4 ☑ Near variants per house

**Landed.** `c2.py` writes 57 near models for the 27 houses: two per house and three for
`resbuild04`, `11` and `26`, the kinds placed most or standing twice on a tile. The runtime needs
no change; a C2 load logs 204 far nodes and 686 near nodes where one model per house gave 336.

- **Recipes.** A variant is one of ten recipes, assigned per house so its variants differ in kind:
  an entrance (a door on a step under a tile hood, an open porch on posts, a gabled portico, a
  vestibule), a ridge chimney or an outside stack on a ridge end, one or two dormers on the seven
  houses with a 3 m roof, a bay window on a side wall, a garage door on eight houses whose
  street wall has three bays or more, and tile hoods over the window bays. The two shopfronts take one
  long canvas awning or one per bay and differ in parapet and roof kit. `resbuild10` is a garage
  with one wide door or two leaves in its street gable.
- **The entrance faces the street.** Every house stands unturned in its template, so
  `C2/ground_layout.json` gives each lot's nearest street. A kind's entrance stands on the wall
  that is nearest on most of its lots, right for 89 % of the placements: all of them for 15
  kinds, and 52 % for `resbuild26` and 58 % for `resbuild08`, the worst.
- **Hull.** The original keeps its collision, so a wall piece stands at most 0.5 m out of the
  hull, a porch, a portico or an awning 1.3 m, a dormer 0.9 m off its slope, and the generator
  asserts the sideways limit. A piece that covers windows spans a whole bay of the wall's grid, so
  no window is cut in any facade row.
- **Atlas.** Two of the four stucco rows are arched under a terracotta hood. The tile roof cells
  stand at 0.74, 0.84 and 0.88 of their textures' luma (`SUBURB_ROOF_LIFT`): the original shows a
  lit slope at its texture's colour and a shaded one at 0.38 of it, the Enhanced light fills both,
  and the values put a roof's mean over a lit and a shaded view near the original's. The grade
  reads the roofs at the textures' luma, so the walls keep A3's level. A roof cell whose brightest
  texel would clip has its contrast pulled in (`_scale_roof`); none clips now.
- **C5 is unchanged.** `awning` moved from `c5.py` to `city_blender.py`; C5's 71 hull files
  regenerate with the same bytes apart from the exporter's version string, and its atlas and ids
  with the same bytes.
- **Cost.** A near model is 46 to 176 triangles, 122 on average, against 26 to 103 before.
- **The hand-over.** The house fades (300 to 450 m) end inside the 3D Scenery band's `near` word
  (400 to 600 m), so at that word a house leaves the screen as a near model and the box shows in a
  spyglass disc and on the map edge. A near variant shares the box's walls, atlas and grade and
  adds no more than a porch to its outline.
- **Not done.** No carport, lean-to or shutters: the first two stand outside the hull, and a
  shutter cannot follow windows the shader picks per building. A variant keeps its house's roof
  tile and stucco family, so the box and the near model agree in colour. The Enhanced light is
  warmer on a wall than the original's, which the atlas does not correct.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** Each house stands in two to four near variants picked per placement, so a street of one
`resbuild` kind no longer repeats one model.

**Evidence (confidence: lead-only).** The C2 template table gives the `resbuild` entries no
`substitute` list, where C5's `cb` entries name their a/b/c/d models. `CityModels`' header says a
hull file holds the near variants of one building model and the stamp's custom data carries the
building's seed. The variant pick works from the seed alone (`CityModels.VariantOf`, A1's
finding), so no substitute is needed.

**Approach.** Author variant recipes in `c2.py` as `c5.py` does (its WALKUP tuple is the pattern):
roof pitch or shape, porch, garage, chimney, colour grade. Take the variant count per house from
A1's placement counts by C5's rule (a third variant from 1,000 placements, a fourth from 2,000).

**Model recommendation.** Not needed; the item is closed.

**Verify.** `--freecam --chapter=C2 --det --graphics=enhanced` through `RunProbe.ps1` with a
`--poses=` file that holds the same pose over two tiles of one template, each pose also at
`--graphics=original`; `CityModelsTests`, the `city-buildings` suite, and the `c2-city` and two
C5 Enhanced golden poses against their pins.

**⚠ Traps.** The original mesh keeps its collision, so a variant must stay inside the original's
hull or a plane will clip a visible wall or hit an invisible one.

## A5 ☐ Look and cost check of the houses on C2

**Goal.** The user has judged the houses at the controls, and the frame cost on the PC and the Deck
is recorded.

**Evidence (confidence: lead-only).** C5's cost was judged at night, and C2 is a daylight chapter
with longer house fades. `.scratchKeep/c5-ground-c24` holds the C5 cost evidence for comparison.

**Approach.** Fly C2's residential districts at Enhanced, capture a montage of original against
Enhanced from the same poses, and put the look question to the user. Measure the frame cost on both
machines.

**Model recommendation.** <TODO: not settled this session>

**Verify.** <TODO: the poses and the cost budget are not settled>

**⚠ Traps.** A look judgement is the user's, taken from a montage; a metric does not park or pass
it. Collect at-the-controls checks into one batch once the self-checkable items are done.

# Wave B, floor and dressing

## B11 ❌ Survey the residential paints and export C2's `ground_layout.json`

**Disproven.** The `resblock` paints do not fit the floor as built, so no `C2/ground_layout.json`
is written. Every one of the 172 `resblock*` polygons reached from `world1` is laid at 128 m per
repeat (each template's ground is a 128 x 128 m quad with UV 0 to 1), and `CityGround.InFrame`
divides world XZ by 256 (`CityGround.cs:400`), so `Resolve` floors none of them. The survey is in
`analysis/c5-ground/FINDINGS.md`'s C2 part (`survey.py --chapter C2`, `export_layout.py --chapter
C2`; both scripts keep their C5 output, and the C5 layout regenerates byte-identical).
Confidence: traced to the shipped data and the code line that rejects it.

In a 128 m frame the paints fit better than C5's: 99.30 % of the 12.075 km² is `U+X V+Z` at 128 m
with whole UVs on world multiples of 128 m, every polygon is clear (no flag, no overlay, no bare
ground), no polygon carries modelled children (no hand-built tile, against this item's trap), and
no lot touches a street. `resblock1` and `resblock2` (9.52 km², 9,161 of the 10,164 stamped houses)
are one block per tile inside a 10 m street cross on the tile edges. The four transition paints
(`resblock_trans1` to `4`, templates `resblock3` to `6`) carry two parallel streets of one family,
a third street that ends inside the tile, and a sand margin. 7 polygons (0.70 %) lie turned or
off-axis and would keep the paint.

What `CityGround` needs, to be decided with the user per the original approach: a tile size per
layout (the export writes `conventions.tile_m`) wherever 256 stands for the repeat, in `InFrame`
(`:400`), the shader's pick and turned UV (`:102`, `:105`), the kerb's metres (`:87`),
`VergeSpanM / 256f` (`:111`), `CellOf` (`:462`) and `CityDressing.TileM` (`CityDressing.cs:33`,
`:322`), set as a uniform in `Bind`; and `CityTraffic`'s own 256 m (`CityTraffic.cs:22`, `:24`) held
off for C2, since `CityDressing` builds traffic whenever it has the car looks
(`CityDressing.cs:579`). Set names, two streets of one family and one cell family need no change: a
C2 layout keys `paints` and `templates` by texture, the name `Resolve` (`CityGround.cs:316`) and
`CityDressing.Lots` (`CityDressing.cs:187`) use. The ending streets have no band form; the floor
image draws them. `export_layout.py --chapter C2 --out <json>` writes that layout today.

Note for B12 (`c5_ground.py`). Reusable as they are, given `TILE_M` and the layout path as
parameters: `_fill_convex`, `lot_mask`, `street_mask` (its u/v branch), `_bbox`, `Layout`, `_cuts`
(lot cutting along a frontage), `_core_cells`, `_pattern`, `_smooth`, `paint_floor`, `_stalls`,
`_stroke`, `_green_share`, `write_png` (byte-stable), `_dump`, `write_layout` (its `about` and
"256 m tile" text aside) and `main`'s `index.json` writer. The roll that keeps a block seamless
(`generate`) is not needed on `resblock1` and `resblock2`, whose streets already lie on the tile
edges. Manhattan-specific: `KINDS` and `LUMA` (night levels, about 35), `WALKUP`, `DOWNTOWN`,
`INNER_WALKUP`, `OPEN`, `COMBOS`, `SIDEWALK_M`, `ALLEY_M`, `RING_M`, `CORE_CELL_M`, `layout`
(verge, ring of lots, aprons, service core, alley), `open_layout`, `_gardens`, `generate_strip`,
`FAMILY_AXES` and the `grid` path. `generate` asserts one `u` and one `v` street
(`c5_ground.py:798`), which the transition paints fail.

Note for B13 (`CityDressing`). The `gd_` kinds resolve per chapter folder:
`CityModels.For(chapter, kind.Name, textures)` (`CityDressing.cs:117`) reads
`<root>/<CHAPTER>/<model>.glb.bin` and that folder's facade atlas (`CityModels.cs:169-181`), so C2
needs its own `gd_*.glb.bin` and atlas, or a fallback to C5's. The tree is one constant species,
`Tree = "citytree"` (`CityDressing.cs:30`), read through `VegetationModels.ForMean(chapter, Tree,
null)` (`CityDressing.cs:110`, far twin `:112`), which resolves `vegetation_models/<CHAPTER>/citytree`
(`VegetationModels.cs:414-418`). The file differs per chapter, the name does not: a C2 palm works
as a `C2/citytree.glb.bin`, while reading C2's `palmtree1` needs the constant made per chapter. Its
`cardWidth: 9f`, `TreeLotM` and half extents (`CityDressing.cs:113-114`, `:42`, `:64`) are the city
tree's. The original templates already stand `palmtree1` cards (5, 9, 4, 4, 4 and 4 per template),
so dressing palms add to the original's.

**Original approach (kept for reference).**

**Goal.** It is known whether C2's `resblock` paints fit the floor's frame, and if they do,
`C2/ground_layout.json` exists with each paint's street bands and standing sets.

**Evidence (confidence: lead-only).** `CityGround.Resolve` returns null for a polygon off the
U+X V+Z 256 m frame with whole UVs on whole tiles, and handles a street cross in another
axis-aligned frame as `turned` (`docs/architecture/Mech3.md`, the `CityGround.cs` entry).
`filmblock1` is on a 64 x 128 m quad. The `resblock` quads were not read. <TODO: the resblock quad
sizes, UV frames and street geometry>

**Approach.** Run `analysis/c5-ground/export_layout.py` against C2, extending it by a chapter
argument if needed. If the paints do not fit the frame, write the finding and decide with the user
whether wave B stops here or `CityGround` grows a second frame.

**Model recommendation.** <TODO: not settled this session>

**Verify.** <TODO: not settled this session>

**⚠ Traps.** This item may end in a disproof. C5 needed per-placement resolution and a keep-paint
rule for hand-built tiles (#366, #363); expect C2 to have hand-built placements of its own.

## B12 ☑ `c2_ground.py`: the suburb block floor

**Landed.** `c2_ground.py` paints three or four variants of each residential paint's 128 m tile: a
parkway and sidewalk past the kerb, one parcel per house with a lawn, walk, driveway, garage pad and
fenced back yard, a service lane where a block has room, and orchards, garden rows or vacant lots on
spare ground. The ground is dry (decision 6): no canopy is painted, and each tree is one `tree` cell
whose rect is the crown's box, over a small soft ground shadow. The streets are painted too
(decision 7): `index.json` says `streets` true, and the floor draws worn asphalt with a dashed centre
line, crosswalk lines and a stop line inside the bands, the same for every variant so tiles meet.
`lamp_pools` false switches off the rule that shows the paint where it outshines the floor near a
kerb. A texel's alpha keeps the paint, used for the transition paints' sand margin. The shared
painting code stays in `c5_ground.py`.

For B13, a per-variant layout holds cells in paint order with `rect` in tile UV and `lot` where a
cell belongs to a house. The regions are `verge`, `sidewalk`, `lane`, `lawn`, `yard`, `drive`, `pad`,
`path`, `patio`, `bed`, `plot`, `tree`, `street`, `sand` and `keep` (stand nothing). Lines are
`fence`, `hedge` or `wall`. The original palm cards keep their spots, which are unpaved.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run. The item's own checks: city units 26 of 26, the
`city-buildings` suite, four golden poses on their pins through `RunProbe.ps1`, a byte-stable rerun,
and C5's floor regenerating to its committed blob hashes.

**Open.** Without trees the floor is 32 to 42 luma brighter than the paint on resblock2 and the
transitions. The polygons off the 128 m frame keep the dark paint and cut hard against the floor.

**Original approach (kept for reference).**

**Goal.** Under Enhanced, a residential block shows a suburb floor between its streets: front lawns,
driveways, paths and back yards cut per house, in two to four variants per paint and set.

**Evidence (confidence: lead-only).** `c5_ground.py` lays out a 1930s Manhattan block (sidewalk
verge, a ring of lots, a paved service core), writes 512 x 512 floor images and a layout JSON per
variant, and is seeded so a rerun writes the same bytes. Its block model does not describe a suburb.
How much of it is reusable (tile roll, seamless edges, lot cutting, `write_layout`) was not read.
<TODO: read `c5_ground.py` past its header and mark the reusable parts>

**Approach.** Write `c2_ground.py` beside `c5_ground.py`, moving the parts both need into a shared
module only where they are the same code. Keep the output format (`<paint>-<set>-<n>.png.bin`,
layout JSON, `index.json`) so `CityGround` loads it unchanged.

**Model recommendation.** <TODO: not settled this session>

**Verify.** <TODO: not settled this session>

**⚠ Traps.** The floor's brightness against C2's daylight paint is a look judgement;
`--city-ground=<folder>` flies a second floor set for the comparison.

## B13 ☑ Yard dressing on the suburb floor, with palms

**Landed.** Under Enhanced the yards of C2's suburb floor are dressed, sparsely, as dry ground is.
`CityDressing.Slots` reads a suburb layout (one that holds a `lawn`, `drive`, `plot` or `tree`
region) by rules of its own, and a city block's layout as before. The palms are the original's
cards: the dressing adds none and keeps its pieces off their spots.

- **Trees (decision 6).** Each `tree` cell stands one tree at its middle on every block, and no rule
  adds another. The species comes from the crown box: `yardtree_citrus` under 4.5 m (the orchard
  grids), `yardtree_broad` (a pepper tree or live oak) from 6.2 to 7.4 m up by a draw,
  `yardtree_mid` (an elm or jacaranda) below, and 12 % of the cells under 6.2 m a
  `yardtree_cypress`. The model is scaled to the cell's side. Near it is a 3D tree (178, 147, 68
  and 51 triangles); far it is a flat canopy, one square of two triangles lying 0.3 m over the
  ground with the crown painted from above and cut ragged by its alpha. The two cross-fade over the
  3D Scenery band (400 to 600 m at `near`), the hand-over every far mesh of the dressing uses.
  `vegetation_models/yardtree.py` writes them under `C2/`.
- **Yards.** Fences, hedges and walls stand on every layout line. A garage stands on 55 % of the
  pads, its doors toward the driveway; a sedan or a pickup on 30 % of the driveways, toward the
  house; a shed (20 %), a washing line (30 %) and ash cans (30 %) in a back yard; a bench on 40 %
  of the patios; a water tank by 45 % of the orchards and a shed on 20 % of the vacant dirt plots.
- **Models.** `city_models/c2_ground_dressing.py` writes C2's own `gd_*.glb.bin` on the suburb
  atlas, with `c5_ground_dressing.py`'s helpers: a weathered board fence, a low stucco wall, and
  the new kinds `gd_garage`, `gd_laundry` and `gd_tank`. C2's `gd_truck` is a pickup with no
  poster. The kinds resolve per chapter folder, so C5 loads none of C2's and stands no suburb kind.
- **No traffic (decision 4).** With the car looks C2 reaches `CityTraffic.Build`, which logs
  `city traffic: none, the ground repeats every 128 m and the lanes are laid for 256 m`.
  `CityTrafficTests.OnlyAGroundAtTheLanesRepeatDrives` covers `Drives`.
- **Cost.** C2 stands 117,955 instances in 1,190 near and 294 far nodes (14.2 MB), of which 16,644
  are trees, 48,021 hedge pieces and 38,473 fence pieces; C5 stands 1,082,133 in 9,096 and 1,441.
- **Brightness.** Whole-frame luma at 300 m against Original: resblock2 +23.2 (the bare floor
  +25.9), a transition tile +9.6 (bare +10.8). The few trees bring back under 3 luma, so the
  dry floor stays brighter than the paint.
- **Weak points.** A flat canopy shows only from above: from a low pass the trees end at the
  band and the houses beyond it stand treeless. The trees are low-polygon at 30 m. A fence or wall
  shows its atlas cell's tile courses. No dressing casts a shadow.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** Fences, hedges, sheds, cars and benches stand in the yards the suburb floor lays out, and
palms stand where C5 stands its city tree.

**Evidence (confidence: lead-only).** `CityDressing` stands the slots of the floor variant drawn at
a block, kept by per-block rolls, from one `KindTable`, with `Tree = "citytree"` read through
`VegetationModels.ForMean`. The `gd_` models live in `data/city_models/C5/`. Both the `gd_` kinds
(`CityModels.For`) and the tree (`VegetationModels.ForMean`) resolve per chapter folder.

**Approach.** Write the C2 slot stamper after `c5_ground_dressing.py`. Reuse the `gd_` kinds; add a
kind only where a suburb needs one the city lacks. Use C2's existing palm vegetation models for the
tree rather than a new model. Decision 6 replaced the last sentence: the trees are yard trees of
their own, and the palms stay the original's cards.

**Model recommendation.** Not needed; the item is closed.

**Verify.** `CityDressingTests` (a synthetic suburb layout and every shipped C2 variant),
`CityTrafficTests`, the `city-buildings` suite, the three C5 golden poses and `c2-city` against
their pins through `RunProbe.ps1`, and the Original and Enhanced captures of one pose file over a
block, a district, a street, an orchard and the desert edge.

**⚠ Traps.** C2's Rich vegetation already keeps clear of the airfield and studio buildings (#476,
#420). Check that it and the dressing's palms do not both plant the same yards.

## B14 ☐ Look and cost check of the finished suburbs, and their test coverage

**Goal.** The user has judged the finished suburbs at the controls, the cost on the PC and the Deck
is recorded, and C2's Enhanced city has the same test coverage as C5's.

**Evidence (confidence: lead-only).** The release tier holds one suite per Enhanced scenery family
(PLAN-prune-release-tests B12). <TODO: name the C5 city suite and golden shots that C2 should
mirror>

**Approach.** Montage and question to the user as in A5, cost on both machines, then extend the
city family's suite to C2 without adding a second suite.

**Model recommendation.** <TODO: not settled this session>

**Verify.** <TODO: not settled this session>

**⚠ Traps.** The complete `RunTests.ps1` stays under 300 s; a new slow shot goes to the release
tier. A suite reads no modding folder and no real user data.

## B15 ☑ A tile size per layout in the floor, its shader and the dressing, and C2's `ground_layout.json`

**Landed.** `CityGround` reads `conventions.tile_m` (256 when absent) into `TileM` and uses it in
`InFrame`, `CellOf` and the shader uniform `city_floor_tile`. `CityDressing` takes the repeat from
the floor's spec. `CityTraffic.Drives` lets cars onto a ground that repeats every 256 m only, so a
128 m layout builds no traffic and gives the career no streets. `C2/ground_layout.json` is in the
repo; C2 keeps its paint until a floor image exists.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run. The item's own checks: city units 23 of 23, the
`city-buildings` suite, the three C5 golden shots on their pins through `RunProbe.ps1`, and a C2
probe with a test floor folder that floors 83 polygons. The traffic gate is not reached on C2 until
the chapter has dressing models, and no unit test covers `Drives`.

**Original approach (kept for reference).**

**Goal.** `CityGround` and `CityDressing` take the repeat of a chapter's paint from its layout, so
C2's 128 m residential polygons resolve to a floor, C5 draws exactly as before, and
`C2/ground_layout.json` is in the repo. C2 starts no traffic.

**Evidence (confidence: traced).** B11's survey: all 172 `resblock` polygons are 128 x 128 m quads
with UV 0 to 1, and `CityGround.InFrame` divides world XZ by 256 (`CityGround.cs:400`), so `Resolve`
rejects them. The other places that hold the repeat are the shader's pick and turned UV (`:102`,
`:105`), the kerb metres (`:87`), `VergeSpanM / 256f` (`:111`), `CellOf` (`:462`) and
`CityDressing.TileM` (`CityDressing.cs:33`, `:322`). `CityTraffic` has its own 256 m constants
(`CityTraffic.cs:22`, `:24`) and `CityDressing` builds traffic whenever it has the car looks
(`CityDressing.cs:579`). `export_layout.py --chapter C2` writes `conventions.tile_m` = 128.

**Approach.** Read the tile size from the layout's `conventions.tile_m`, 256 when absent, and pass it
to the shared shader as a uniform set in `Bind`. Gate traffic on the layout rather than on a chapter
name. Export and add `C2/ground_layout.json`; with no floor image `CityGround.Load` still returns
null, so C2 draws as before until B12 lands.

**Model recommendation.** High. The shader text is shared with C5 and its goldens must not move.

**Verify.** A unit test resolves a 128 m polygon against a 128 m layout and rejects it against a
256 m one. C5's goldens hold in the complete battery.

**⚠ Traps.** The 7 turned or off-axis polygons keep the paint: the `turned` rule admits flagged
polygons only, and nothing in C2 is flagged. The transition paints' ending streets have no band
form, so B12's floor image draws them.

## B16 ☑ Roof colours rolled per placed house from a wider palette

**Landed.** Under Enhanced every placed C2 house rolls its roof colour by its seed, with no tie to
its kind's original colour (decision 9). A street of one kind shows mixed roofs, and the far box and
every near variant of one placement show the same roof.

- **Palette.** `city_atlas.SUBURB`'s `ROOF_PALETTE`, sRGB as the roof shows, with slots of 32. Tile
  roofs: maroon (78, 44, 42) 5, brick red (108, 56, 46) 6, orange-red terracotta (132, 74, 54) 5,
  faded clay (156, 116, 96) 3, brown (98, 74, 58) 4, cream (184, 172, 152) 3, buff (164, 142, 110)
  3, weathered grey-green (104, 108, 94) 2, slate (90, 92, 96) 1. The three flat-roofed kinds
  (`resbuild13`, `14`, `25`) roll among grey-green felt (96, 97, 79) 14, tar grey (74, 74, 76) 10
  and gravel tan (128, 118, 98) 8. The building's brightness roll (plus or minus 20 %) and its
  warm or cool lean (10 %) apply on top, so two houses on one colour still differ.
- **Data.** `c2.py` writes the palette as `C2/facade_roofs.png.bin`, a 32 x 2 strip (row 0 tiles,
  row 1 flat roofs, a colour repeated over its slots), and paints two neutral roof cells on the
  free atlas rows 4 and 5, a tile pattern and a tar pattern at a linear mean of 0.25. A house's
  roof faces, and its porch, hood and dormer tiles, sit on those rows. Its doors, panes and vents
  stay on the kinds' roof cells of rows 0 to 3, so they keep their colours.
- **Runtime.** `CityModels.LoadFacade` reads the strip where a folder ships one and puts the
  folder's hulls on `LookCode(rolled: true)`: a roof face of a family from `TileRoofFamily` up
  takes the slot the seed's roof roll picks, times `RolledRoofGain` on the neutral cell, ungraded.
  No chapter is named. C5 ships no strip, so it keeps the unrolled text and its files.
- **Grade.** `c2.py` still grades a house from its kind's roof cell, so every grade is the one A4
  wrote and the walls stand where they stood.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run.

**Goal.** A street of one house kind reads as mixed roofs under Enhanced, a district from 300 m
and 700 m reads as one town, and no house changes its roof colour at the hand-over.

**Evidence (confidence: looked at).** The dressed suburb's street pose showed rows of one kind under
one maroon, cream or buff roof. `CityModels` already rolled a roof per building for C5's tile
families from a constant palette, by the seed in the stamp's custom data that the box and the near
model share.

**Approach.** Keep the colour in data: a palette strip beside the atlas, sampled by the roll C5's
tile roofs use, and neutral roof cells so the strip is the roof's whole colour. The rolled text is
the lit text with the roof's one line swapped, as the text without window lights is a cut of it,
so C5's shader text is the same string and its goldens hold.

**⚠ Traps.** The roll reads the family, not the surface class alone: a roof-class face on rows 0 to
3 keeps its cell, which is how a door leaf holds its colour. A new piece that should follow the
roof goes on row 4 or 5. The neutral cells are painted at `ROLLED_MEAN` and the shader multiplies
by `RolledRoofGain`, its inverse; change both together. A rolled roof skips the grade, so a palette
colour is the colour shown in full light, and the Enhanced light lifts it a step. The Original look
is untouched: it draws the original meshes.

## B17 ☑ Detailed yard trees on the Appalachian hero builder

**Landed.** `yardtree.py` imports `appalachiatree.py`'s skeleton, bark, leaf-card and atlas functions
and gives them open-grown shapes with a short trunk and a low, wide crown. C2 stands six species:
California pepper tree, coast live oak, an elm or jacaranda, eucalyptus, an orange tree and Italian
cypress, the first three in two shapes. A near model is 220 to 664 triangles and serves the whole
near band; the far tier is the flat canopy, painted from the near model's leaf cards seen from
above. Each tree takes an instance colour from its seed, the same on its near and far twin.
`CityDressing` gains a tinted kind flag, further shapes per sized tree kind and the oak and gum
shares.

**Verified.** The complete `RunTests.ps1` passes on the merged tree with every item in: units 10,837 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 223 s. The release tier did not run. The item's own checks: targeted units 38 of 38, the
`city-buildings` suite, the format gate, four golden poses on their pins, and APPALACHIA's 33 models
regenerating byte-identical.

**Goal.** A yard tree reads as a tree from 30 m beside a palm card: a trunk and limbs, and a ragged
crown with sky through it.

**Evidence (confidence: traced).** The user asked for it on the first yard trees: "build some more
detailed trees look at the appalachian hero models if we can reuse them or build something
similar". An Appalachian hero is about 2,240 to 2,490 triangles and its species are an eastern
forest's, grown tall and narrow.

**Approach.** Reuse the builder, not the models. No middle tier: a yard crown is small enough for one
model.

**Traps.** At 12 m the leaf cards show as flat sheets. The tint reaches the bark. The trees are
about 3.3 times heavier than the first ones, and no frame cost is measured.

## B18 ☑ The turned residential polygons are floored

**Landed.** A clear polygon whose paint has a layout entry and whose UV lies in one of the eight
axis-aligned frames of the repeat (`CityGround.Frames`) other than `U+X V+Z` now stands its own set
and reads the floor at its own UV, as a square one does (`framed` in the census, not `turned`). On
C2 that is the 7 polygons B11 counted, 0.084 km²: five mirrored `U-X V+Z` (four whole tiles of
`resblock1` and `resblock2` at x -1536 to -1664 and -1280 to -1408, and a 9 m sliver of `resblock2`
within `FrameSlack`) and two half-turned `U-X V-Z` triangles of `resblock_trans1`. The C2 log reads
`floored=166 turned=0 framed=7 other_frame=6`, was `floored=159 turned=0 other_frame=13`.
`CityDressing.Stand` takes the frame: a slot's place goes through it to the world, and its heading
turns with it, so a mirrored polygon's pieces turn but are not mirrored. Traffic lays no lane on a
framed polygon; no driven layout has one.

**Verified.** The complete `RunTests.ps1` passes on the merged tree: units 10,843 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 288 s. The goldens under `-Release` pass with every release-only shot on its pin, the two re-pinned Enhanced C5 shots among them. The release tier's engine suites did not run.

**Goal.** The mirrored and half-turned residential tiles show the floor, with their houses on its
lots, instead of the dark blurred paint cut hard against the floor.

**Evidence (confidence: looked at).** The stamper places a decoration at its quad UV through the
triangle's own UV-to-world map (`Clutter.PlaceOnTriangle`), so on a mirrored or turned polygon a
house stands where its painted roof is in that polygon's UV, with the template's own basis. The
floor in the polygon's UV puts every lot under its house. Captures at Enhanced: a mirrored tile and
its frame-0 neighbour show mirror-image lots, each house on its lot. C5's three golden poses and
`c2-city` keep their pins, and C5's census is unchanged (`framed=0`).

**Approach.** A third admission beside the square and the turned rules, by a property of the
polygon (clear, in a frame), never by chapter. The shader needs nothing: the floor arm already
reads UV, and the cell pick reads world XZ, whose tile lines fall on whole UVs in every frame.

**⚠ Traps.** A mirrored frame mirrors the floor image, so a marking laid for right-hand traffic is
on the left on those 5 polygons (0.068 km²). The crossings captured show crosswalk pairs across the
whole road and read the same either way; a mirrored floor image set would fix it and was not made.
A house keeps the template's basis while its lot mirrors, so a garage door or driveway can sit on
the far side of its house on a mirrored tile. Six C2 polygons, 0.385 km² (3.2 % of the residential
ground, between x -7168 and -3968, z -4096 and -3200), still keep the paint: they are triangle strips whose
triangles each lie in `U+X V+Z` but at different whole UVs, joined through zero-area seam
triangles, and `InFrame` wants one whole offset per polygon. A per-triangle frame test floors all
six, but it also floors one clear `cblock7` strip (and admits flagged ones) on C5 and moves C5's
two Enhanced goldens, so it waits on a decision to re-pin them.

## B19 ☑ The strip polygons are floored

**Landed.** `CityGround.InFrame` tests every triangle with its own whole-UV offset and skips a triangle of no area (`ZeroAreaM2`), so a triangle strip that seams its UV at a whole repeat through zero-area triangles is in frame. C2's six strip polygons (0.385 km², between x -7168 and -3968, z -4096 and -3200) are floored: `floored=172 turned=0 framed=7 other_frame=0`. C5 floors three more: two flagged `cblock3` polygons on node g4702 with the bare set (155,818 m² and 63,360 m²) and one clear `cblock7` polygon on g4704 (93,690 m²). C5's log reads `floored=2027 other_frame=20`. The two Enhanced C5 goldens are re-pinned: the new street runs rebuild the city-wide traffic loops, so cars stand elsewhere at frame 120. With `CSVM_CITY_TRAFFIC=off` the night shot is unchanged.

**Verified.** The complete `RunTests.ps1` passes on the merged tree: units 10,843 passed and 6 skipped, engine 594 passed and 5 skipped with engine errors clean, 13 golden shots hash-identical, 288 s. The goldens under `-Release` pass with every release-only shot on its pin, the two re-pinned Enhanced C5 shots among them. The release tier's engine suites did not run.

**Goal.** No residential block on C2 keeps the dark blurred paint beside the floor, and C5's dock wedges read as city floor.

**Evidence (confidence: looked at).** Before, the C2 strips showed the blurred original paint cut against the floor. After, floor, lots and dressing agree across each seam. On C5, g4704's buildings stand on their lots, and g4702's black wedges continue the street grid.

**Approach.** One test per triangle in place of one offset per polygon; nothing else changes.

**⚠ Traps.** g4702's smaller polygon carries authored factory halls, and the bare floor lays park lots and trees against them. The same look ships on 82 flagged C5 polygons (5.98 km²): downtown hand-built tower blocks, dock factories, building sites and the CTF bases. A rule that keeps the paint wherever an authored building stands un-floors 72 polygons (about 5.4 km²), downtown included, and turns it back to dark paint, so the look stays as shipped (Decision 10).
