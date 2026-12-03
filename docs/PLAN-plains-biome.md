# Generated worlds, the Plains biome

**ACTIVE PLAN** (written 2026-11-29). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan builds the first biome no chapter shows (#450): the Great Plains wheat belt of Kansas,
Oklahoma and the Texas Panhandle in the 1930s, a mixed belt of living fields and drought ground on the
one-mile survey grid, with farmsteads, grain towns and pirate bases at derelict farms. It follows
[`generated-biomes.md`](generated-biomes.md)'s recipe on its untried path: a look brief the user signs
off stands where a chapter's measurements and shots would, and everything no chapter has (ground
pictures, buildings, tents, crates, trees) is generated. It also builds the first destructible
generated models, which every map can reuse. #450 is the plan's source; it was filed in this session
and is open.

Out of scope, each its own parked issue: roads, rail lines and rivers (#452, with the depot and the
water tower), animated tumbleweed (#453), and a biome's own sky, light and weather (#454; the Plains
borrow C2's until then). The sandstorm weather event and oil derricks are out with no issue. The work
lives on the `genworld` branch and reaches main only with the career milestone; nothing lands on main.

## Milestone goal

- `--stage=generated:plains,<seed>` lays a rolling plain cut by dry breaks, with a rare butte, under a
  true-mile survey grid of wheat, fallow and stubble fields, and drought patches on some seeds.
- Farmsteads (some derelict), grain towns with an elevator, and pirate bases (derelict farms with tents
  and crates) stand on the grid, with shelterbelts and farmstead trees.
- Every new model is generated, destructible, and swaps to a wreck variant on death.
- Missions name the elevators as landmarks and the towns and pirate bases as sites; Amarillo's board
  offers the biome's contracts, and every career job flies over it.
- The desert's and the islands' worlds do not move.

**No network lines.** Graded roads, rails and rivers are #452's layer; this plan lays nothing that a
line would carry, so that layer starts from a clean world. The farm tracks of decision 20 are ground
paint on the survey lines, not a network: no traffic, no grading, no bridges.

## Decisions (2026-11-29)

| # | Question | Decision |
|---|---|---|
| 1 | Which Great Plains | **Mixed belt**: gold and green wheat with brown fallow strips; drought ground (scoured fields, drifted fence lines) on some seeds, its share a profile value |
| 2 | Survey grid against the 1 km tiles | **World-space field at the true mile** (1,609 m sections, 402 m quarter-quarters), like the pads and highlands; costs no tile classes; tiles carry only the natural land |
| 3 | Field edges on 64 m quad texturing | **Snap each survey line to the nearest quad edge**: straight lines, fields 6 or 7 quads (384 or 448 m), the mile true on average; the no-grid rule still holds for natural ground |
| 4 | Palette | **Ripe wheat, young wheat, ploughed fallow, stubble** (each with a 90 degree row variant), **scoured earth and drift sand**, **short-grass prairie, red-brown breaks earth**; no creek-bottom green |
| 5 | Water | **Dry draws only**; a flowing river is #452's |
| 6 | Relief | **Rolling**: swells of about 10 to 30 m, breaks 40 to 80 m deep on most seeds, a butte of 30 to 90 m on some; the exact targets come from real elevation data in the brief |
| 7 | Buildings | **Farmstead** (frame house, gambrel barn, windmill, round grain bins) and **grain town** (elevator, false-front stores, houses); rail buildings wait for #452. One **large barn open at both ends** that the smaller planes can fly through |
| 8 | Missions | **Elevator a landmark, towns sites** for strikes and ground defences; **derelict farms with tents and crates are pirate bases**; farmsteads otherwise scenery; pads as shipped |
| 9 | Pirate props | **All generated** (tents and crates), the first destructible generated models, reusable on every map |
| 10 | Destruction | **Every new model gets a wreck variant** from its generator, swapped in on death with the borrowed explosion and smoke, under the chapters' hit-point and wreck rules. The models carry **their own destructible definition built in code** (no name match to a chapter definition), which can throw debris and pass blast damage to neighbours; each model names its effects in one place, so our own effects (#455, parked) only change those names |
| 11 | Plants | **Shelterbelts** along some section lines and round farms, **farmstead trees** (dead at derelict farms); no scrub, no lone cottonwoods; tumbleweed is #453 |
| 12 | Borrowed chapter | **C2** for sky, light, effects and set pieces; a biome's own sky is #454 |
| 13 | Density | **About one farmstead per section, a third derelict; 2 to 4 towns and 2 to 4 pirate bases a world**, all profile values; Deck frame time checked before any rise |
| 14 | Port | **Amarillo**: grain, cattle, helium |
| 15 | Reference pictures | **Gathered by the orchestrator** (public-domain FSA photographs at the Library of Congress, aerial views of the survey grid), kept outside the repo; the user strikes any before signing the brief |

## Brief verdicts (A1)

| # | Question | Decision |
|---|---|---|
| 16 | Relief against the real plains | **Swell doubled**: the measured plains are about ten times flatter than C2; amplitude 20 to 30 m over about 3,000 m, slope p50 about 0.02 to 0.04 |
| 17 | Wheat season | **Ripe and young wheat mix field by field** on every world |
| 18 | Breaks and butte caps | **Decision 6 stands**: no Black Mesa-sized mesa |
| 19 | Pictures with no reference | Gambrel barn, round grain bins and the 1930s grid from the air are **judged against the brief's descriptions** |
| 20 | Farm roads (added during A2) | **Dirt tracks on the section lines** (B4) **and a lane from each farmstead to the nearest section track** (D7), drawn as an edge overlay on the quads either side of a snapped line; a crossing or a lane's T draws as one worn junction, not two tracks over each other |

## ⚠ Read this before implementing anything

No claim here has been disproven yet. The evidence is uneven:

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | none | |
| **Direction sound, magnitude a judgement call** | none | |
| **Leads only, no mechanism yet** | A1 to E10 | Everything rests on the grilling and on `generated-biomes.md`'s recipe, which no briefed biome has tested. Correct the recipe wherever it proves incomplete. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy. Item agents run in their own worktrees.

## What the data actually ships

What the session established about the existing machinery (from a read-only search, not yet traced
per item):

- A profile names its borrowed chapter in one field (`"chapter": "C2"`, `desert_profile.json:3`).
  Profiles name no buildings; their only model names are `plants.bed_tree_models`.
- Buildings are placed by the tile scripts' `OBJECTS` dicts, `(kind, name, x, z, heading, radius[,
  chapter])`, a node copied by name from a chapter (C2 by default), checked and written by
  `tile_core.add_objects` (`tile_core.py:435`). The base-flat takes C2's filmbuild08/01, apbuild03 and
  resbuild04; the airfield adds C1's hangars, water tower and fuel station.
- No chapter object is named tent, barrel, barn, farm, windmill or silo. C3 has destructible crates
  (`crate**`, `CSVM.Tests/NameResolverTests.cs:62-68`), which decision 9 does not use.
- A building generator exists: `CSVM/data/city_models/c5.py` on `city_blender.py`, run by
  `scripts/MakeVegetationModel.ps1 -Folder city_models -Species c5 -NoRender`, exporting
  `<chapter>/<model>.glb.bin` that `CSVM/src/Mech3/CityModels.cs` loads. Those models dress clutter
  template stamps (`Clutter.cs` `CityOf`), not gamez nodes; stamps are not anim anchors, so a dressed
  building never dies. No generated model yet stands alone, collides, or dies.
- Tile objects reach the scene through `GeneratedWorld.AddObjects`: the donor node is copied by name
  (`Donors.Copy`, `GameZ.CopySubtree`), placed by `Stand` and added to its partition cell, so
  WorldBuilder builds its collision from `IntersectSurface`. A copy carries no hit points; it is
  destructible only when a C2 anim definition's name matches it, and one copy can match many (huts
  carry 18 `grasshut_fire` definitions, `git log --grep="generated-biomes"` 0d3845e74).
- Chapter death: `DestructibleDamage.SpendHealth` runs the damage stages, then `RunDeathSequence`;
  `ApplyDeathSwap` switches the definition's healthy role nodes off and its destroyed role on. A
  collider's `Disabled` follows visibility (`WorldCollision`), so the wreck's colliders take over.
  `Destructibles.Register(def, node, hp)` attaches a definition directly; `ZeppelinRuntime` does this
  with a definition built in code.
- Generated ground textures one 64 m quad at a time (`GeneratedWorld.AddTextures`), on 1 km tiles.

The trace behind these bullets is read-only (an orchestrator subagent); C6 re-reads each member before
building on it.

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

### Wave A, the reference

1. ☑ A1 The look brief, signed off
2. ☑ A2 Ground pictures and palette contact sheet

### Wave B, the land

3. ☑ B3 Profile and tiles: rolling land, dry breaks, rare butte
4. ☑ B4 The survey grid, field kinds and drought patches

### Wave C, the models

5. ☑ C5 The farm and town model generator, with wreck variants
6. ☑ C6 Destructible generated models

### Wave D, the settlement

7. ☑ D7 Farmsteads, towns and pirate bases on the grid
8. ☑ D8 Shelterbelts and farmstead trees
11. ☑ D11 Crops on the fields, explored

### Wave E, missions

9. ☑ E9 Elevator landmarks, town and pirate-base sites
10. ☑ E10 The Amarillo port, and every career job flown

## Dependency and parallelism notes

A1 blocks everything. A2 then B3 then B4 is a chain, each waiting for the user's verdict on its
montage. C5 needs only A1 (its models are judged against the brief) and can run beside A2 to B4; C6
needs C5's wreck variants. D7 needs B4 and C6; D8 needs B4 and can run beside C5 and C6. D11 needs B4
and touches no profile file D7 or D8 edits until it lands a `cover` entry, so it can run beside them. E9 needs D7;
E10 needs E9. File contention: B3, B4, D7 and D8 all edit `plains_profile.json` and `plains_tiles.py`,
so never run two of them in parallel worktrees; C5 owns `CSVM/data/plains_models/` (or wherever the
generator lands), C6 owns the C# destructible path.

---

# Wave A, the reference

## A1 ☑ The look brief, signed off

**Landed.** The user signed the brief off. It lives outside the repo at
`Z:\CSVM\.scratchKeep\plains-brief\` (`brief.md`, 32 public-domain pictures with `sources.md`, the
elevation script and data); its numbers are below, its verdicts are decisions 16 to 19.

Measured over 12 km windows at 64 m spacing from AWS Terrain Tiles (USGS 3DEP, public domain), with the
definitions the desert and island tables use (slope across 64 m, relief within 512 m, a peak over the lowest
ground within 1.5 km):

| Reference | Slope p50/p90/p99 | Relief 512 m p10/p50/p90 (m) | Peaks p50/p90 (m) | Highest over lowest (m) |
|---|---|---|---|---|
| C2 hill country | 0.13/0.31/- | 72/113/184 | 153/222 | - |
| Plains, rolling (7 windows) | 0.009/0.032/0.069 | 2/6/13 | 16/25 | 39 to 87 |
| Plains, breaks (Gove, Beaver, Canadian) | 0.013-0.041/0.045-0.089/0.09-0.19 | 4-12/9-24/19-37 | 30-57/43-83 | 106 to 169 |

No Plains window has a quad steeper than 0.7. B3's targets: swell amplitude 20 to 30 m over about 3,000 m
(decision 16), no hills or ridges; slope p50 about 0.02 to 0.04, nothing over 0.7 (no rock); highest point 60
to 110 m over the lowest; breaks 40 to 60 m deep (80 m on deep seeds) with walls of slope 0.15 to 0.3, on 0.7
of seeds, the band 8 to 20 % of the map; dry draws 5 to 15 m deep and 200 to 400 m wide; a flat-topped butte
40 to 90 m high and 300 to 800 m across on 0.3 of seeds. Ground shares (from the decisions, not measured):
fields 65 to 75 % of the map (wheat 55 %, fallow 30 %, stubble 15 % of field area), prairie 15 to 25 %, breaks
earth 3 to 10 % on breaks seeds, drought on half the seeds covering 10 to 30 % of field area there,
settlements 1 to 2 %.

**Goal.** A look brief the user signs off: the land in the user's words (decisions 1 to 15), target
numbers from real landforms, and reference pictures, so every later montage has something to stand
beside.

**Evidence (confidence: lead-only).** `generated-biomes.md` "The reference" defines a brief's contents;
no brief has been written before.

**Approach.** Gather public-domain FSA photographs (farmsteads, elevators, fields, shelterbelts, drought
ground) and aerial views of the survey grid into a folder outside the repo. Measure height, slope and
relief percentiles, breaks depth and butte height from public elevation data over rolling central and
western Kansas and the Panhandle breaks; set ground-share targets from the decisions. Write the brief,
send a contact sheet of the pictures, and ask the user to strike any and sign off.
<TODO: which elevation dataset and which sample areas.>
<TODO: where the brief's text lives: the run log, or a repo doc without the pictures.>

**Model recommendation.** <TODO>

**Verify.** The user's sign-off through AskUserQuestion.

**⚠ Traps.** No picture or downloaded data enters the repo. Real numbers stand where a chapter's would;
a number near them does not settle a look.

## A2 ☑ Ground pictures and palette contact sheet

**Landed.** `CSVM/data/generated_ground/plains_ground.py` makes eight grounds (`plains_prairie`,
`plains_breaks`, `plains_wheat_ripe`, `plains_wheat_young`, `plains_fallow`, `plains_stubble`,
`plains_scoured`, `plains_drift`), edges for breaks and drift, and two overlays with no normal map,
`plains_track_edge` (a 7 m track: grassy crown, two ruts, dust, verge) and `plains_track_junction` (a
quarter junction, drawn from a corner). The user accepted the sheet with young wheat muted toward
prairie-03's olive, and asked for merged crossings. `ground_textures.py` falls back to the recipe's
`FILES` when no `<biome>_profile.json` exists (B3 deletes `FILES` once the profile names the grounds;
the kind names are placeholders B3 and B4 may rename) and draws optional `OVERLAYS`. The desert's and
islands' bytes do not move. Sheets: `Z:\CSVM\.scratchKeep\plains-brief\a2\`. The prairie's tussocks
(2.5 m, sparse) and the scoured ground's crust cracks (3 m, faint) are fine enough to read as grain from the
air rather than as specks; each recipe keeps its draws in order, so the other grounds keep their bytes.

What B3 and B4 inherit:
- One texture repeat is 256 m (`GeneratedWorld.MetresPerRepeat`), not one quad; field rows have periods
  that divide 256 m.
- **No turned textures.** A field's 90 degree row variant is a u/v swap for that field's quads at the
  one UV line in `GeneratedWorld` (`su = v.X/repeat`); the ground normal frame comes from `dFdx(UV)`, so
  lighting follows.
- **Tracks need a C# pass.** `AddEdges` picks edges from the neighbour's ground kind and skips them on
  fielded ground. B4 adds a pass per quad side where `TrackAt(qx, qz, dx, dz)` holds, using the same
  strip UVs and `palette.TrackEdge`, ungated by ground kind; then, per corner where both meeting sides
  carry a track, a junction pass with `u = sx ? 1-fx : fx`, `v = sz ? 1-fz : fz` and
  `palette.TrackJunction`. A T needs no extra rule.
- No paved ground yet; B3 adds one in a new group for the pads.
- The existing 256 m repeat mirroring shows a mirror-image pattern on prairie from altitude; judge it in
  B3's in-game montage.

**Goal.** The Plains ground pictures (decision 4), 256 px and 1024 px, judged on a contact sheet before
any landform work.

**Evidence (confidence: lead-only).** `generated-biomes.md` step 2; `CSVM/data/generated_ground/
<biome>_ground.py` on `ground_textures.py` makes them.

**Approach.** Write `plains_ground.py` (`BIOME`, `SEED`, `GROUNDS`, `RELIEF`, `PALETTES`, `EDGE`,
`GROUPS`) with ripe wheat, young wheat, ploughed fallow and stubble, each with a 90 degree row variant,
scoured earth, drift sand, short-grass prairie and breaks earth. Show the contact sheet beside A1's
pictures.

**Model recommendation.** <TODO>

**Verify.** The user's verdict on the contact sheet. <TODO: a tiling check at quad scale.>

**⚠ Traps.** A wrong palette is cheap here and costly once every shot carries it. The drought and breaks
grounds sit close to the desert's palette; the fields are what separate the biomes.

# Wave B, the land

## B3 ☑ Profile and tiles: rolling land, dry breaks, rare butte

**Landed.** `plains_profile.json` over C2 and `plains_tiles.py` on `tile_core.py` (29 tiles: one plain class `P`, seams
`PP`, `PPa`, `PPb`, the airfield and `base-flat`) launch `--stage=generated:plains,<seed>`. Every landform is a
world-space field held off pins, so the tiles carry no class or seam for any of them: the swell (`swell` 3,000 m, depth
14), the dry draws (the `channels` group, 9 m deep and about 300 m wide on the plain, no bed plants), and two new profile
groups that lay nothing in the desert and islands (`seed_share` 0). `breaks` cuts one draw across the map on 0.7 of
the seeds, 40 to 60 m deep (80 m on a fifth of them), with side gullies stretched across it out to 850 m;
`buttes` raises one flat-topped butte on 0.3 of the seeds, off the pins and the breaks, and `mesas` (the user's verdict on
the first montage: keep the butte, add mesas) one to three caprock mesas on 0.4 of them, 40 to 90 m high and 600 to
1,500 m across, beside the breaks first: a flat cap, a thin rounded edge, a cliff at 0.55 for 0.55 of the height, then a
talus skirt at 0.18 (`GeneratedWorld.Grid.BreaksAt`, `LayButte`, `LayMesas`, `ButteSite`). The grounds are keyed by role: prairie is sand, breaks earth is rock with `rock_slope` 0.15,
which the game applies only where the breaks or a butte carved the ground, drift sand is the beach a landlocked world
never lays; scrub borrows the drift's files and paving the desert's `desert_paved` (a group added to `plains_ground.py`
would move its track overlays' bytes). `plains_ground.py` keeps `FILES` for the five field kinds until B4 names them;
every picture regenerates byte-identical.

Over seeds 1 to 20, with A1's `measure.py` definitions on the central 12 km at 64 m:

| Measure | Now | A1 target |
|---|---|---|
| Slope p50/p90/p99, max | 0.017/0.064/0.258, 0.60 | p50 0.02 to 0.04; nothing over 0.7 |
| Relief within 512 m p10/p50/p90 | 5/12/42 m | about 3/8/20 on breaks seeds, 2/6/15 without |
| Peaks over lowest within 1.5 km p50/p90 | 38/83 m (rolling seeds 24 to 28 at p50) | 16/25 rolling, 30-57/43-83 breaks |
| Highest over lowest per map | 54 to 188 m, p50 109 | 60 to 110, up to 170 on deep breaks |
| Breaks | 14 of 20 seeds, 40 to 80 m deep, walls p99 0.24 | 0.7 of seeds, 40 to 60 (80), walls 0.15 to 0.3 |
| Band (relief over 20 m) | 19 to 28 % on breaks seeds, 5 to 16 % without | 8 to 20 % |
| Butte | 6 of 20 seeds, 46 to 77 m high, 366 to 789 m across | 0.3 of seeds, 40 to 90 m, 300 to 800 m |
| Breaks earth | 4.5 % of the map on breaks seeds | 3 to 10 % |

A deep-breaks seed with a mesa beside the draw reaches 188 m, past the 170 m ceiling. The band runs over its target by the cut alone (a tenth of the depth or more) is
10 to 15 %. The slope p50 sits under the doubled target: a deeper swell pushed the rolling relief past 15 m first.

**Verified.** The complete battery on the career branch at 4c858779a, which holds B3, B4 and C6, passed in 290.4 s: units 9795 passed (6 skipped), engine 619 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** `--stage=generated:plains,<seed>` lays rolling land with dry breaks and a butte on some seeds,
textured with A2's prairie and breaks grounds, matching A1's numbers.

**Evidence (confidence: lead-only).** `generated-biomes.md` step 3; `BiomeProfile.Known` discovers
`plains_profile.json`; `plains_tiles.py` on `tile_core.py` writes `plains.json`.

**Approach.** Copy the desert profile, set `"chapter": "C2"`, the ground kinds and the pad values; write
`plains_tiles.py`. Cost each shape in tiles first: a world-space field held off pins costs none, a new
corner class or seam multiplies the solve set. The breaks are cut as dry draws; the butte as a field
or a set piece. <TODO: which shapes are tiles and which are fields.>

**Model recommendation.** <TODO>

**Verify.** A table of now against A1's targets; a montage beside A1's pictures (overviews, Enhanced
obliques, Rich on and off); the desert's world hash unmoved (seeds 1 to 40, both layouts, as `git log
--grep="generated-biomes A1"` describes); `RunTests.ps1 -Quick`.

**⚠ Traps.** Every profile key is required, and a new group lays nothing in the desert and island
profiles. Natural ground keeps the no-grid rule.

## B4 ☑ The survey grid, field kinds and drought patches

**Landed.** A new profile group, `fields` (`seed_share` 0 in the desert and islands), and `GeneratedWorld.Grid.LayFields`
after the pads. Quarter-quarter lines (402.336 m, every fourth a section line) run across each axis from a seeded origin,
each rounded to its nearest quad edge (`Grid.SurveyX`, `SurveyZ`), so fields are 6 or 7 quads and the grid drifts against
the tiles. A quad is clear inside the border strip, on sand, with no corner carved over 1 m, off pads (a pad is a clearing:
no corner on one), paving and the held boxes. A field is laid whole or not at all, so every field edge is a survey line:
each of its quads must be clear and off the rock and scrub edge fields, and `keep_share` 0.5 of them no steeper than 0.1
and off a draw's side (`bed_above` 0.35). Clipping fields per quad, the first try, drew stair-stepped outlines along
the draws and the breaks. Each quarter section is one farm growing one crop, and `odd_share` 0.25 of its fields draw their own (the user's verdict on the first montage: the grid reads in half-mile blocks). A seeded hash picks each crop (`pasture_share` 0.04 of quarter sections stay prairie whole, then wheat 0.55 with
half of it young, fallow 0.3, stubble the rest); the field draws whole over its sand in the profile's own ground
(`grounds.wheat_ripe` and the others, optional entries, so `plains_ground.py`'s `FILES` is gone and every picture
regenerates byte-identical; the wheat is then muted 0.15 and the fallow 0.08 toward the stubble and prairie mean, `MUTE`), with no rock or scrub fade. Rows turn on alternate fields (a chequerboard) by a u/v swap
at the one UV line; the ground normal's cotangent frame takes both UV derivatives, so a swap lights as a mirror does.
Drought on half the seeds: `Grid.Scour` cuts 10 to 30 % of the field quads (seeded share, by a quantile of a 900 m
noise) along the noise contour, scoured earth inside, and the beach edge overlay (drift sand) lines field edges and
fence lines within `drift_band` 0.03 of it. Tracks: every section line and 0.25 of the half-mile lines' sections, where
both quads beside the line are clear and no steeper than 0.15, so they stop at the breaks and pads; `AddSurvey` draws
A2's strip per tracked side and the junction per corner where two tracked sides meet. `Grid.TrackAt`/`LayTrack` are
D7's way in for farm lanes. Stones keep off fields. Fields and tracks stop at the border strip, which the map edge
repeats as prairie. A field edge on a tile seam shows nothing: every field texture is world-mapped and the seam's
heights and normals are shared.

Over seeds 1 to 20, on the central 12 km (inside the border strip), by quad:

| Measure | Now | A1 target |
|---|---|---|
| Fields, share of the map | 71.6 % mean (59 to 74 on breaks seeds, 74 to 87 without) | 65 to 75 % |
| Prairie (incl. the breaks band's grass) | 24.3 % (12.6 to 33.3) | 15 to 25 % |
| Breaks earth | 4.2 % of the map, all seeds | 3 to 10 % on breaks seeds |
| Wheat / fallow / stubble, of field area | 55.9 (ripe 28.2, young 27.7) / 29.8 / 14.3 % | 55 / 30 / 15 % |
| Drought seeds, scoured share of field area there | 10 of 20, 15 to 29 %, mean 21 % | half the seeds, 10 to 30 % |

**Verified.** The complete battery on the career branch at 4c858779a, which holds B3, B4 and C6, passed in 290.4 s: units 9795 passed (6 skipped), engine 619 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** A true-mile survey grid laid in world space over the rolling land, its lines snapped to quad
edges, its quarter-quarters textured as wheat, fallow and stubble with alternating row directions, the
breaks left as prairie, and drought patches on some seeds.

**Evidence (confidence: lead-only).** Decisions 2, 3 and 1. Pads and the islands' highlands are the
existing world-space fields to follow.

**Approach.** A new profile group (section size, quarter split, field-kind shares, drought share and
patch size) that lays nothing in the other profiles. Lines round to the nearest 64 m quad edge, so a
field is 6 or 7 quads wide and the grid drifts against the 1 km tiles. Fields stop at the breaks and
on steep ground. Dirt tracks run on the section lines (decision 20) through A2's track and junction
passes. <TODO: how the grid sets a quad's ground kind, and whether a pad overrides a field.>

**Model recommendation.** <TODO>

**Verify.** A montage (overview from altitude, low oblique across the grid, a drought patch) for the
user's verdict; the desert hash unmoved; `-Quick`.

**⚠ Traps.** A field edge falling on a tile seam must not show the seam. Snapped fields read blocky up
close: if the user rejects the look, a field mask in the ground shader is the alternative decision 3
turned down.

# Wave C, the models

## C5 ☑ The farm and town model generator, with wreck variants

**Landed.** `CSVM/data/plains_models/` (`plains.py`, `plains_textures.py`, `plains_render.py`) on
`city_blender.py`'s builder writes 16 models to `models/<model>.glb.bin` with their textures beside
them: farmhouse, gambrel barn, windmill and grain bin (each with a derelict variant), the fly-through
barn, timber and concrete elevators, stores A to C, town houses A and B, wall and bell tents, crate
and crate stack. Node and material rules for C6 are in `docs/tooling.md`, "Plains models", and
`plains.py`'s docstring. The user's verdicts: per-type wrecks with a scorch plate about 1.2 times
the footprint; derelict bin rust as streaks; one grain bin per model (D7 places rows of two to
four); a wreck keeps the paint of whichever variant died (`_derelict` material twins, `char` never
swapped). Montages: `Z:\CSVM\.scratchKeep\plains-brief\c5\`.

What C6 and D7 inherit:
- Triangles per model stay at or under the C5 city models' near and far counts for a like
  footprint; the concrete elevator's far mesh (108) is the one over. Near counts: 10 (crate) to 274
  (concrete elevator: two red bands round each silo, a gallery with the co-op's name board on both
  faces, a cut-out ladder); wreck nears 24 to 222. LOD distances and the Deck draw cost are D7's.
- The fly-through barn (40 m wide, 44 m long, 30 m to the ridge) has a passage 34 m wide and 15 m
  high. Each side clears, by planes.zbd's spans: the Hoplite 12.6 m, the 11.6 to 12.6 m planes (Bloodhawk,
  Fury, Devastator, Brigand) about 10.7 to 11.2 m, the 15.4 to 15.9 m planes (Hellhound, Peacemaker,
  Kestrel) about 9 m, the Firebrand 7.3 m, the Warhawk 6.0 m and the Balmoral 3.4 m.
- Debris pieces are generic planks and sheets.
- The generator script pins Blender 5.2, which is no longer installed; the models were made with
  5.3 (`-Blender`). Under 5.3 the C5 city models do not regenerate byte for byte, so do not
  regenerate them until the pin is settled.

**Goal.** Generated models for the farmstead (frame house, gambrel barn, windmill, grain bins, with
derelict variants), the grain town (elevator, false-front stores, houses), wall and bell tents and
crates, each with a wreck variant, judged in a montage beside A1's pictures. One large barn is open at
both ends, wide and high enough for the smaller planes to fly through, with a collision mesh that leaves
the passage clear (decision 7).

**Evidence (confidence: lead-only).** The C5 generator (`CSVM/data/city_models/c5.py`,
`city_blender.py`, `MakeVegetationModel.ps1`) is the pattern to follow.

**Approach.** A new Blender generator beside `city_models` on `city_blender.py`'s helpers, writing
`.glb.bin` near and far variants and wrecks. <TODO: folder name, texture approach, polygon budgets, LOD
distances.>

**Model recommendation.** <TODO>

**Verify.** A model montage (each model, its derelict variant and its wreck) for the user's verdict.
<TODO: a Deck draw-cost check.>

**⚠ Traps.** Nothing copies a game asset; the models are original. Crates and tents are meant for every
map, so they carry no Plains-only texture.

## C6 ☑ Destructible generated models

**Landed.** `CSVM/src/Mech3/GeneratedModels.cs`: `GeneratedWorld.AddObjects` builds each `model`-kind
object (`SeamTiles.TileObject.ModelKind`) as gamez nodes, a root `pm_<model>_<index>` over `pm_healthy`
(near mesh, merged hulls), an inactive `pm_destroyed` (wreck, wreck hulls, debris) and an empty
`pm_site`; only hulls are solid, and their meshes are hidden at wiring. After the bootstrap
`WorldSession` registers one definition built in code per model with `Destructibles.Register`
(reset state, the `{0.60, 0.30}` smoke and fire stages, the death swap and burst); the node then throws
the debris on the session clock, seeded by the world seed and index, and passes delayed blast damage
(crate, crate stack, grain bin) through `DamageAt`. Hit points with their chapter sources, the
definition and the effect names are in `docs/formats/destructibles.md` "Generated models"; each model
names its effects in one `ModelEffects` record in `Specs`. A derelict placement's wreck draws the
`_derelict` twins and never swaps `char`. `--debug-models[=names]` stands a row at the first pad for
probes; nothing else places a model yet (D7), so the desert's and islands' gamez are unchanged.

What D7 and E9 inherit:
- The effects resolve on every chapter a biome can borrow: all five names ship in each of the eight
  chapters' `cam_anim`, a generated islands world (C3) binds and resolves 34 of 34 world effects
  (`--effects-test`), and the `generated-models` suite checks C2's and C3's programs.
- ⚠ A capture within about 70 m of a model shows no fire or smoke: the borrowed effects author a
  near fade (`large_fireball`, the sputter and smokeball puffers: `NEAR_FADE` 70 m) that culls every
  particle nearer than that view depth (`Puffer.DistanceAlpha`), as in the original. Frame a probe
  from 100 m or more; the grasshut's own fire authors no near band, which is why it drew close up.
- Models draw with no baked vertex shade (flat under Original); the far boxes and LOD distances are
  not used yet; debris settles at the generator's rest pose, not on sloped ground.
- A model's team is null (neutral scenery); a pirate base's structures need a team for E9.

Montage: `Z:\CSVM\.scratchKeep\plains-brief\c6\montage.png` (standing, chain reaction, fire and
smoke, the barn's death burst, wreck and debris at rest, Enhanced, derelict wreck paint).

**Verified.** The complete battery on the career branch at 4c858779a, which holds B3, B4 and C6, passed in 290.4 s: units 9795 passed (6 skipped), engine 619 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** A generated model placed in a world collides, takes damage, plays the borrowed explosion and
smoke on death, and swaps to its wreck, under the same hit-point and wreck rules as chapter objects.

**Evidence (confidence: lead-only).** Chapter destructibles swap to a wreck model; no generated model
stands alone, collides or dies today (the C5 city models dress clutter stamps). The chapter path is
in "What the data actually ships" above.

**Approach.** Build each generated model as gamez nodes at world build, the way
`GeneratedStones.AddMeshes` appends code-built meshes: a root, a `healthy` child and an inactive
`destroyed` child (the wreck), `IntersectSurface` on, triangles read through the glTF loader CityModels
uses. Attach a destructible definition built in code with `Destructibles.Register` after bootstrap
(decision 10, the `ZeppelinRuntime` precedent), never by name match: hit points per model, damage stages
(smoke, then fire), a death that swaps `healthy` for `destroyed`, thrown debris from wreck pieces the
generator exports, blast damage to neighbours for chain reactions, and the effects named in one place
per model. **First step:** check that the borrowed effect calls (`large_fireball`,
`large_black_smokeball` and the sputter smokes) resolve when C2's mission program is not the one loaded
(the islands borrow C3), since tents and crates go on every map.

**Model recommendation.** <TODO>

**Verify.** <TODO: an engine suite that destroys each model and checks the wreck; a probe strike on a
generated crate stack.> Goldens unmoved; the 8-chapter regression unchanged.

**⚠ Traps.** Damage is simulation state: a generated destructible must stay deterministic and must not
move the chapters' goldens.

# Wave D, the settlement

## D7 ☑ Farmsteads, towns and pirate bases on the grid

**Landed.** `CSVM/src/Mech3/GeneratedSettlements.cs`, called at the end of the `Grid` constructor after `LayFields` on
its own `Random(seed*7919+47)`, appends `model` objects to `Grid.Objects` (so `GeneratedSites`' probe keeps strikes off
them) and lists each settlement in `Grid.Settlements` (kind, middle, claimed area, front, a farm's lane) for E9 and D8.
A new profile group, `settlements`, holds every count (all 0 in the desert and islands). In order: grain towns at
section crossings (`towns_min`/`max` 2 to 4, 3.2 km apart) on 4 x 4 clear quads no steeper than `town_slope` 0.04
whose main street is tracked, in one of three seeded plans: false-front stores along one side (some past the cross
street) with the elevators across the street; stores facing each other with the elevators past the cross street; or
stores in an L up the cross street. Each plan stands a timber elevator by the track (on half, a concrete one beside it)
and town houses behind the stores; a concrete elevator carries one of `GeneratedModels.ElevatorNames` painted names
(`elevator_concrete`, `_2` to `_4`, made-up co-op and grain-company names), hashed from the crossing and the seed so the
settlements' stream draws no more. Then the fly-through barns (`barns_min`/`max` 1 to 2) on a quad corner, passage along a grid axis, prairie
under it for the first half of the tries, with ground no higher than 4 m over its floor, no track within 8 m and no
claim for `barn_approach` 300 m past either end, 40 m across. Then a farmstead per section (`farms_per_section` 1):
a 2 x 2 quad yard in the corner a quarter-quarter line makes with a tracked section line, house, gambrel barn,
windmill and two to four bins in one of three plans (`FarmPlans`: bins in a row, an L or a square; the barn beside the
lane, behind it or side-on), mirrored by a seeded flip, and a one-quad lane `LayTrack` lays in from the track between the yard's quads (the junction pass draws the T).
`derelict_share` 0.33 of the farms, ranked by a draw less `drought_lean` 0.3 on scoured ground, take the derelict
variants; `bases_min`/`max` 2 to 4 of them are pirate bases with two wall tents, a bell tent, two crate stacks and three
crates at the back of the yard. Every yard's quads are cleared (`Grid.Yard`, `YardAt`), a farm's, base's or barn's to
the profile's gravel `yard` ground (`plains_yard`, a fine warm brown-grey gravel tinted in warmer, cooler, lighter and
darker patches of packed earth, `Grid.GravelAt`; the barn's 2 x 2 quads are its apron, its approach beyond them
prairie). Where gravel meets prairie or natural ground its outline is organic: a box-filtered gravel share wobbled by
two noises (`Grid.YardField`) rounds its corners and wanders up to about 15 m in and out of its quads, with the edge
overlay `plains_yard_edge` fraying it a further 16 m; at a field or across a track it stops square on the quad side.
The crop and grass cards keep off the gravel and the overlay where it is half opaque. A settlement's yard quads clear their
fields (`Grid.Yard`), and each cleared field runs back in, rows, mapping and scour as the field's, up to a noisy
prairie margin round the gravel (`Grid.RunInField`: the distance from the gravel quads less 32 m, wobbled up to 24 m by
a 160 m and a 56 m noise), so a field ends in a ragged unploughed margin and no prairie square shows. A farmstead's yard is fenced, open at its lane, and three living farms in four keep a cattle pen by the barn (`GeneratedFences`). Only the quads a
town model's footprint reaches take the gravel (`Site.Gravel`), so a town is a gravel strip or L along its street: no field,
stone or Rich plant there (the density mask is 0), which also keeps the fields under buildings whole-quad and consistent.
Models keep off pads, held boxes, paving, carved ground (breaks walls, butte and mesa slopes) and steep quads through
`Grid.SettleClear`, the clear rule B4's fields now share. LOD: each model's `far` and `wreck_far` meshes stand beside
the near ones and Godot's visibility range hands over at `GeneratedModels.LodMetres` 500 m, the middle of the city
models' 400 to 600 m near-to-box band. Unit tests read models engine-free through `GeneratedModels.Folder`, which the
test assembly binds off `res://` so no glTF is loaded.

Over seeds 1 to 20 (farms count partial sections at the border strip, about 8 x 8 a world):

| Measure | Range | Mean |
|---|---|---|
| Farmsteads (incl. derelict and bases) | 63 to 80 | 71 |
| Derelict (incl. bases) | 21 to 26 | a third |
| Pirate bases | 2 to 4 | 2.9 |
| Grain towns | 2 to 4 | 3.0 |
| Fly-through barns | 1 to 2 | 1.5 |
| Models a world | 436 to 546 | 495 |

Frame time on the user's PC (RTX 5080), seed 1, Enhanced and Rich, 400 m up looking over farms and a pirate base,
`--perf --no-vsync`, the shipped counts against every count 0 through `--debug-biome` from the same pose, two pairs
back to back (PERF-9), medians of the settled windows: `frame_ms` 1.39 and 1.41 against 1.22 and 1.25 (+0.16 ms),
`proc_ms` 0.93 and 0.95 against 0.79 and 0.81, `gpu_ms` 0.77 in all four. The cost is CPU, the 516 destructibles'
script pass; the draw cost does not register here.

The desert's and islands' hashes over seeds 1 to 40 (the A1 harness) are unchanged. Montage:
`Z:\CSVM\.scratchKeep\plains-brief\d7\d7_montage.png`. A Deck frame-time check at the shipped density is owed.

**Verified.** The complete battery on the career branch at 01c15b638, which holds D7, passed in 432.5 s: units 9820 passed (6 skipped), engine 619 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** About one farmstead per section (a third derelict), 2 to 4 grain towns and 2 to 4 pirate bases
at derelict farms (tents and crates beside them) stand on the grid, all profile values.

**Evidence (confidence: lead-only).** Decisions 8 and 13.

**Approach.** Place farmsteads at field corners from B4's grid, towns at section crossings on flat ground,
pirate bases at a share of the derelict farms; derelict farms follow the drought patches. World-space
placement, not tile objects (sections do not line up with tiles): a profile-gated placer appends
`PlacedObject`s in the `Grid` constructor after the pads, on its own `Random(seed*7919+k)`, keeping off
`PadAt`, the held boxes, paving and cones as the pad field does. `Grid.Objects` then feeds `AddObjects`
and `GridProbe.Occupied`, and `Solve` sees the same objects; the reserved `"model"` kind in `AddObjects`
takes C6's generated models. Each farmstead gets a lane to the nearest section track along quad
edges (decision 20), through B4's `TrackAt`.

**Model recommendation.** <TODO>

**Verify.** A montage for the user's verdict; a Deck frame-time check at the shipped density; the desert
hash unmoved; `-Quick`.

**⚠ Traps.** Density is frame time on the Deck; measure before raising it.

## D8 ☑ Shelterbelts and farmstead trees

**Landed.** `CSVM/src/Mech3/GeneratedTrees.cs` and a new profile group, `trees` (all 0 in the desert and islands, so
`Create` gives null there). Rows do not ride the plant scatter: `ClutterBuilder.Along` keeps lattice candidates by a
weight, which scatters a band rather than laying rows, and its stamps are added kinds that draw only under Rich and need a
chapter card, which no plains species has. So the trees have their own placement, `GeneratedTrees.Place` (pure), run on the
first follow on its own `Random(seed*7919+53)` and outside the grid, so no hash, site or golden can move. Shelterbelts
stand along `belt_share` 0.15 of the section-line miles (one draw per mile between crossings, on a seeded side) and on
the north (-z) and west (-x) sides of `farm_belt_share` 0.5 of the living farmsteads, never the side their track runs:
`rows_min` 3 to `rows_max` 5 rows `row_metres` 4.5 apart from `offset_metres` 10 off the line (6 m off a yard), about
14 to 23 m across the crowns. Planted rows, not ruled lines: each belt draws on its own sub-stream and bends 1 to 2.5 m
over 80 to 200 m, a row starts and ends up to two steps ragged, a tree stands every 0.75 to 1.3 of `tree_metres` 5,
jittered ±0.8 m along and ±1 m across, sized 0.8 to 1.2 of its row. One tree in 13 is missing, one in 70 starts a run of
2 to 5 missing, and a gap of 8 to 25 m crosses the whole belt every 150 to 450 m; farm windbreaks take the same noise.
The outermost rows are cedars, the middle row tall cottonwoods (scale 1.3 to 1.6, 13 to 16 m), lower cottonwoods between.
Every tree keeps inside the border strip on a `SettleClear` quad no steeper than `max_slope` 0.12 and no yard, off every
settlement's area grown 10 m (towns, a barn's approach) and `track_clear` 8 m from any track, so a belt gaps at crossing
tracks, lanes, pads and the breaks. Each living farmstead's yard takes `yard_trees_min` 3 to `yard_trees_max` 6
broadleaves 10 to 22 m round its house, clear of its models and lane; a derelict farm or pirate base `dead_min` 1 to
`dead_max` 3 dead trees.

Models: `data/vegetation_models/plainstree.py` builds `PLAINS/cedar` (36 triangles), `PLAINS/deadtree` (232, trunk
0.44 m at the foot, limbs 0.22, forks 0.12, twigs 0.06, so its limbs read at 130 m) and `PLAINS/cottonwood` (203, a
broad 11.7 m crown, 9.8 m tall, pale dusty olive over light grey bark, from `citytree.py`'s builders), with `_far`
stand-ins (11, 30 and 24), written under Blender 5.3. Rich on and off follow the chapters, whose trees stand in both modes (the original's cards) and gain near 3D
models under Rich: Rich on draws each near model inside the 3D Scenery band and its stand-in past it, Rich off hides the
near cells and draws the stand-in at every distance, as an Original card. The material is `VegetationModels`' with a
new `scaled` flag (the instance basis sets the size), lit and fogged, under an authored 4 to 5.5 km fade the clutter
scale stretches. Never solid, as no chapter tree card is; craters and the map edge leave them.

Over seeds 1 to 20: 15,418 to 30,058 trees a world (mean 23,000): broadleaves 6,780 to 14,443, cedars 8,591 to 15,561,
dead 30 to 59, 221 to 311 in yards; placement takes 60 to 270 ms on the first follow. The desert's and islands' hashes
over seeds 1 to 40 (the A1 harness) are unchanged.

Frame time on the user's PC (RTX 5080), seed 1, Enhanced and Rich, `--perf --no-vsync`, the shipped counts against every `trees` count 0 through `--debug-biome` from the same pose, medians of the settled windows (PERF-9). 290 m up over a farmstead with its windbreak and a section belt: `frame_ms` 1.56 and 1.84 against 1.55 and 1.62, `gpu_ms` 0.98 and 0.99 against 0.98 in both, a third pair (2.58 against 3.49, off the higher) disturbed by outside load. 400 m up looking over a belt at range: 1.91 against 1.87 and 1.88, `gpu_ms` 1.10 against 0.98 and 0.99. The cost sits inside the noise on this GPU, about 0.1 ms of GPU at most; first follow pays the placement (110 to 170 ms in game) and about 150 ms of build. A Deck frame-time check at the shipped density is owed.

Montage: `Z:\CSVM\.scratchKeep\plains-brief\d8\d8_montage.png` (the overview from 3.2 km, a section belt at about 150 m with Rich on and off, a farmstead with its yard trees and windbreak, a derelict farm's dead trees, the perf pose, beside shelterbelt-01 to 04, farmstead-04 and derelict-01).

**Verified.** The complete battery on the career branch at 63ddbb309, which holds D8, E9, D11 and E10, passed in 322.8 s: units 9853 passed (6 skipped), engine 620 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** Windbreak tree rows along some section lines and round farmsteads, and a tree cluster at each
farmstead (dead at derelict farms), under Rich and with Rich off.

**Evidence (confidence: lead-only).** Decision 11. `plants.bed_tree_models` and the vegetation
generators exist. <TODO: whether rows along a line fit the plant scatter or need their own placement.>

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** A montage, Rich on and off, for the user's verdict.

**⚠ Traps.** <TODO>

## D11 ☑ Crops on the fields, explored

**Landed.** A profile ground names its Rich cover (`cover`, `cover_height`, `cover_keep` on `grounds.*`),
which `GeneratedWorld.CoverPicks` turns into cards-only picks ahead of the chapter's. The Plains grow `wheat` on ripe
(0.8) and young (0.45) wheat and short sparse prairie grass (0.7, 0.6); stubble, fallow and
scoured earth stay bare. `wheat` is a third `GroundCover.Cover`: the crops' lattice and art, each card two quads crossed
35 degrees about its row and dithered out edge on, so a row keeps its body from every heading. Turned fields need nothing:
the lattice lives in texture space, so B4's u/v swap turns the cards with the painted rows. A generated world grows its
picks unmasked (its mask is density noise). No far shells draw past the cards. The cards keep off the tracks, their
junctions and the yards (`GeneratedWorld.Grid.Bare`), and a wheat card's ends keep off them too. `--debug-crops=rows|crossed`
switches to C1's card rows. Desert and islands hashes unmoved (seeds 1 to 40); C1's crop field at the same pose is
pixel-identical before and after. On the RTX 5080 at 2560x1440 the cover costs no GPU time (median `gpu_ms` 2.40 against
3.00 with Ground Cover off at 2 m over ripe wheat, 3.8 against 4.2 at 30 m: the cards hide the ground they stand on).
The Deck check is owed.
Montage: `Z:\CSVM\.scratchKeep\plains-brief\d11\`.

The field rows are laid by eye, as a horse or an early tractor ploughed: they wander slowly, jitter in spacing, vary in
depth and break in short stretches, and the fallow carries clumps and two curved wheel tracks (`plains_ground.hand`,
`wheel_tracks`). The wheat cards thin card by card from 40 to 120 m (`GroundCover.WheatThin`), so their lattice never
fades as one stripe. Montage: `Z:\CSVM\.scratchKeep\plains-brief\rows\`.

**Verified.** The complete battery on the career branch at 63ddbb309, which holds D8, E9, D11 and E10, passed in 322.8 s: units 9853 passed (6 skipped), engine 620 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** Standing crops on B4's fields under Rich, near the camera: wheat rows on ripe and young wheat
(gold and green), short straw on stubble, bare fallow, judged in a montage at low altitude. An
exploration: the outcome may be a landed cover, or a recorded reason it does not fit.

**Evidence (confidence: lead-only).** C1's fields already grow crops: `GroundCover`
(`CSVM/src/Mech3/GroundCover.cs`, its summary) grows grass tufts and crop rows from new-art cards on the
textures a chapter's `vegetation.json` entry picks as `cover`, near the camera only, on a lattice in the
ground's texture space so a crop row runs along its field's painted rows (`RowsAlongV`, the row map);
`GroundCoverShells` is the shells alternative under the same Ground Cover word. Generated ground is not a
chapter texture with a `cover` pick, and B4 turns a field's rows by swapping its u and v.

**Approach.** Trace how `cover` reaches `GroundCover` and `VegetationGround.PaintedSurface` for a chapter
texture, then find the smallest way for a biome profile to name cover for its own grounds (wheat ripe,
wheat young, stubble) and for the row direction to follow B4's turned fields. Reuse C1's crop cards where
their look fits; generate cards beside the vegetation models where it does not. Prairie tufts (the
gap B3 found: Rich adds almost nothing on prairie) may ride the same path.

C1's crop rows only read well from the right perspective (the user's judgement). The Plains own their
field textures, row spacing, row direction and crop heights, so D11 is free to improve on the
technique rather than copy it. Prototype at least two candidates on the same fields and compare them in
one montage: for example shells whose height map is generated from the field's own rows (so the rows
hold their shape from any heading), row-aligned geometry strips near the camera, or a depth effect in
the field ground shader; and judge each looking along the rows, across them and diagonally, at 30 m
and 150 m, against C1's card rows as the baseline. Shells do not look good near the camera (the user's
judgement): a shell candidate covers the far band only, fading in past a distance the montage settles,
with a near technique (cards or row strips) inside it, and the hand-over between the two is judged too.

**Model recommendation.** <TODO>

**Verify.** A montage at 30 to 150 m over a ripe, a young and a stubble field with Rich on and off, rows
on a turned and an unturned field, each candidate looking along, across and diagonally to the rows
beside C1's card rows, for the user's verdict; desert and islands hashes unchanged; frame
cost near the ground noted for the Deck.

**⚠ Traps.** Cover is a render-side Rich layer: it must not touch the deterministic world or the
goldens. A card row that ignores B4's u/v swap runs across the painted rows.

# Wave E, missions

## E9 ☑ Elevator landmarks, town and pirate-base sites

**Landed.** Career side only; `GeneratedWorld` is untouched. `GeneratedSites.From` names each town's timber elevator (the
`elevator_timber` object inside the town's area) as a landmark of kind `elevator` after the grid's own, and `Circuit` gives
it a ring of `ElevatorRing` 500 m joined to the nearest lane, net `gen_elevator_<n>`; a patrol on a catalogue with
circuits flies one, the drawn route index picking among them (one volcano at most, so the islands draw as before). The
catalogue offers the grid's towns and pirate bases as `SiteCatalogue.Settlements` (`SettlementSite`: kind, middle, the
claimed square's half diagonal as radius, clearance height). `MissionGenerator.SettlementFor` draws on its own
`settlements` stream: a strike takes a pirate base, a town or the pads as before, each as likely; a ground defence a town
or the pads; a catalogue without settlements (every chapter, the desert, the islands) draws nothing. What each targets:
- **Strike on a pirate base:** the base's own models, every `pm_` root within its radius (its house, barn, windmill and
  bins, derelict, and its tents and crates), put on the enemy team by `Site.AdoptCamp` for that sortie only, so the world
  as laid stays neutral and no hash moves. Only the flak is placed, 200 m round the base. The briefing pins the base.
- **Strike on a town:** the sortie's own supply dumps (a medium pad's 3 or 4) in a ring in the town's back lots, as on a
  pad: a town held by pirates, their stores the target. The town's buildings stay scenery. On a world that built the
  crates and tents (`SupplyDump.Buildable`), each dump is our own models (`SupplyDump.Layout`): two or three crate
  stacks, two to five crates and up to two wall or bell tents, scattered within 9 m of every stack so one stack's blast
  fells the rest, drawn on a `Random` seeded by the dump's number and position, so a sortie lays it the same each time
  and no mission or career stream moves. The first stack, at the middle, is the counted pool. A post-and-rail pen
  25 m square, open on one side, stands round each dump (scenery: no collision, no pool). After the placer,
  `SupplyDump.Settle` moves a dump whose pen would straddle two grounds (gravel and prairie, a field's edge, a scour
  edge) or come within 4 m of a track to the nearest spot on one ground, searched in fixed 6 m rings out to 72 m
  under the placer's own fit and spacing rules; nothing is drawn, so every mission draw stays.
- **Ground defence at a town:** the client's supply dumps there, the same ring, with its flak.

Why the town is not its own targets: the loss share (`SiteLost`) counts the site's buildings and raiders aim through the
`career_target_*` holder bias, so a town of 15 to 20 generated buildings would make the defence near unlosable and need a
second bias path; the placed dumps reuse both unchanged.

Seeds, Plains world 3 (`--stage=generated:plains,3`, 3 towns and 3 bases unpinned; a strike's airfield pin moves the
settlements): `--career-seed=35` strikes the pirate base at (-9728, -448), threat 1, 14 of its models the targets and no flak;
`--career-seed=14` strikes the town at (-8064, -4416) with 3 dumps; `--career-seed=4` defends the town at (-3200, -1152) with 3
dumps; `--career-seed=16` patrols `gen_elevator_0`. A temporary engine suite (`.scratchKeep\plains-brief\e9\E9ProbeSuites.cs.txt`)
won all four (every target destroyed, every enemy down) with engine errors clean. The desert's and islands' hashes over
seeds 1 to 40 are unchanged (`ALL dd099f9d…`). Captures of world 3's base at (-11584, -7680) burning, from about 185 m:
`Z:\CSVM\.scratchKeep\plains-brief\e9\base_burning_f150.png` and `_f300.png` (damage-lab freecam, its panel in the frame).

**Verified.** The complete battery on the career branch at 63ddbb309, which holds D8, E9, D11 and E10, passed in 322.8 s: units 9853 passed (6 skipped), engine 620 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** Each town's elevator is a landmark (patrol waypoint, zeppelin circuit); a town and a pirate base
are sites a strike or ground defence can name, beside the pads.

**Evidence (confidence: lead-only).** `SiteCatalogue`, `MissionGenerator.PadsFor` and the volcano
landmarks are the pattern (`git log --grep="generated-biomes C15"`).

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** Probe strikes on a town and a pirate base won with zero engine errors. <TODO: seeds.>

**⚠ Traps.** A chapter catalogue offers no towns, so chapter sorties stay as they were.

## E10 ☑ The Amarillo port, and every career job flown

**Landed.** Data and tests only; no career code changed. `career_ports.json` gains a last row, `amarillo`: "Amarillo", world
C2 (the chapter the plains borrow), region Colorado, 35.22 N 101.83 W, no shipyard, nation Republic of Texas, not lawless,
biome plains, place "the Texas Panhandle", dear MachineParts, cheap Fuel, no region start. Appended, so every earlier port's
id and index stands (a unit test lists them). Why each field:
- **Region Colorado:** the nearest existing region on the map (Sky Haven about 620 km off, Hollywood about 1,500 km), as
  Barstow and Waimea took their nearest. Its threat floor is Colorado's 2, and Sky Haven's board now adds a plains contract
  after its own through the neighbour stream, its own offers unmoved.
- **Nation Republic of Texas:** the atlas polygon Amarillo stands in (no other polygon is within the Panhandle), and a
  `Nation` faction appended last to `career_factions.json`, shaped as the other map nations (no livery, the four pirate
  gangs its enemies and each of theirs, the eight nation jobs). Amarillo is a lawful port, so the law's fee, closure and
  hunts act there. `Factions.Assign` weighs the home nation by the port flying a generated contract's biome, so plains
  contracts hire Texas, not Hollywood. The factions, cargo and options tests check invariants, not the table's rows.
- **No shipyard:** like the other generated ports; Hollywood, Sky Haven and Manhattan keep the yards.
- **Goods:** `GoodsKind` gains Grain, Cattle and Helium, appended (a save names a kind). A port's `dear` and `cheap`
  are lists. Amarillo is cheap in Grain, Cattle and Helium and dear in MachineParts (machinery, windmill and pump parts);
  Sky Haven, the zeppelin haven next door, is dear in Helium, Manhattan in Cattle beside MachineParts, Kapuai in Grain
  beside Fuel. A captured hull's crates draw over every kind.

The plains are landlocked, so no Amarillo contract rolls a coast; the board and briefing say "Over the Texas Panhandle".

Probes: a temporary engine suite (`Z:\CSVM\.scratchKeep\plains-brief\e10\E10ProbeSuites.cs.txt`, removed from `CSVM/src`) took
the first offer of each job from Amarillo's board (`new ContractBoard(amarillo).Refresh(careerSeed, day)`), flew it the menu's
way over its own Plains world, and won each with zero engine errors (strike targets destroyed, every enemy downed, prize
zeppelins struck and boarded from astern, the bounty quit after its ace). Base defence: a scratch gang (career seed 15)
ambushed on its way to Amarillo.

| Job | Career seed, day | Contract seed | Plains world | Threat | What flew |
|---|---|---|---|---|---|
| Patrol | 1, 13 | 1284372234833086878 | 1365917483 | 3 | 8 enemies on `gen_elevator_1` |
| Strike | 1, 9 | 17581797723560143337 | 1834785970 | 4 | 7 targets, 8 enemies |
| Bounty | 1, 5 | 17824934507139967398 | 558548079 | 3 | ace and escort on `gen_lane_2_0` |
| Duel | 1, 17 | 14569962492481185345 | 1898808198 | 4 | the ace alone |
| ClientDefence | 1, 1 | 998287747098025162 | 604408804 | 2 | `multiplayer1zep`, 6 raiders |
| ZeppelinAssault | 1, 1 | 4319838722236146573 | 1420050285 | 4 | `multiplayer1zep`, 8 escorts, boarded |
| CargoRaid | 1, 1 | 9904933811496376502 | 2007901793 | 3 | `cargozep2`, 6 escorts, boarded on the crane |
| Escort | 1, 1 | 2367643108745155387 | 1959452702 | 4 | `multiplayer1zep`, 9 raiders |
| GroundDefence | 1, 12 | 13622545394351257274 | 1003012625 | 3 | 4 dumps in the town at (-704, -10944), 8 raiders |
| Defence | 15, 0 | 12493868850030613987 | 672579516 | 2 | the gang's Pandora, 6 raiders |

Unit tests: `CareerGeneratedWorldsTests` (Amarillo's row and index, its board plains-only over every job C2 flies, Sky
Haven's plains offers, the older-save load), `CareerPortsTests`, `CareerCargoTests`, `CareerFactionsTests`, `CareerOptionsTests`;
targeted Career|Port|Site|Mission|Generated 1,396 passed.

**Verified.** The complete battery on the career branch at 63ddbb309, which holds D8, E9, D11 and E10, passed in 322.8 s: units 9853 passed (6 skipped), engine 620 passed (3 skipped) with engine errors clean, goldens 14 hash-identical.

**Goal.** Amarillo's board offers the Plains contracts (grain, cattle, helium), and every career job flies
over a Plains world.

**Evidence (confidence: lead-only).** `generated-biomes.md` step 5: a `career_ports.json` row with its trade
goods, appended so saved port indices stand.

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** Every career job won on a Plains world by probe; the complete battery.

**⚠ Traps.** Port rows are appended, never inserted. The career screens are placeholders.
