# Generated biomes

A generated world is laid from a biome and a seed (`--stage=generated:<biome>,<seed>`). Four biomes ship: `desert`
over C2, `islands` over C3, `plains` over C2 and `appalachia`, the ridge-and-valley, over C2. This page is how to add another: the files a biome is, the order to build it in, and
the rules its look and its missions are held to. The code is described in
[`architecture/Mech3.md`](architecture/Mech3.md) (`BiomeProfile`, `GeneratedWorld`, `ParallelRidges`, `TileSolver`) and
[`architecture/Session.md`](architecture/Session.md) (`GeneratedSites`, `SiteCatalogue`, `MissionGenerator`). The
career's view of generated worlds is in [`career-mode.md`](career-mode.md).

## What a biome is

A biome is files, with no code list to edit: `BiomeProfile.Known` finds every `<biome>_profile.json`.

| File | What it holds | How it is made |
|---|---|---|
| `CSVM/data/generated_tiles/<biome>_profile.json` | Every runtime value: the borrowed chapter, ground kinds and their textures, sea layouts, surf, hills, fields (ridges, parallel ridges, lines, volcanoes, reefs, jungle, pads), plants, stones, map, the names of its sky states | Written by hand, retuned in the biome lab |
| `CSVM/data/generated_tiles/<biome>_tiles.py` | The landforms: corner classes, seam crossings and profiles, interior features, ground rule, weights, objects, paint | Written by hand on `tile_core.py`'s interface (its docstring lists the names) |
| `CSVM/data/generated_tiles/<biome>.json` | The tile set the solver lays | `python <biome>_tiles.py` |
| `CSVM/data/generated_ground/<biome>_ground.py` | The ground pictures' recipe: `BIOME`, `SEED`, `GROUNDS`, `RELIEF`, `PALETTES`, `EDGE`, `GROUPS`, optional `ROWS` and `ROW_FADE` | Written by hand on `ground_textures.py` |
| `<biome>_*.png.bin` and `hd/` | The ground pictures, 256 px and 1024 px | `python <biome>_ground.py` |
| `CSVM/data/generated_tiles/<biome>_lighting.json` | The biome's Enhanced lighting tune, in `lighting.json`'s form under the biome's name in capitals | Copied from the borrowed chapter's entry, retuned in the lighting lab, which saves here |
| `CSVM/data/generated_tiles/<biome>_cloud_shadows.json` | The biome's cloud shadow and volumetric cloud tune, in `cloud_shadows.json`'s form under the same key | Copied from the borrowed chapter's entry, retuned in the cloud lab, which saves here |
| `CSVM/data/generated_tiles/<biome>_<state>_weather.zrd.json` | One weather state the profile's `sky.states` names: fog, sun and Original light in a chapter weather reader's keys (unzbd's JSON form), plus `CLOUD_LAYER`, `SKY_ZENITH` and `VALLEY_MIST` | Written by hand |
| `career_ports.json` row, its trade goods (`dear`, `cheap`) among its fields | A port whose board offers the biome's contracts | Appended, so saved port indices stand |

Every profile key is required. A group a biome does not use gets values that lay nothing, in every other profile
too, so a new group never changes an older biome.

### A biome's sky

No generated biome reads the shared `lighting.json` or `cloud_shadows.json`: its two tune files are its own, and
the shared tables hold chapters only. A biome whose `sky.states` is empty still draws the borrowed chapter's weather
(the install's `weather.json` of the borrowed mission) and its dome. A biome naming a state draws that state's
weather file and a dome built from it (`BiomeSky`) in place of both, in Original and Enhanced graphics. A stage flies
the first state, or the one `--sky=<state>` names. A career sortie over the biome rolls one of its states on its
contract seed, every state as likely, in place of the chapter weather its contract rolls. To add a state, add its
name to `sky.states`, write `<biome>_<state>_weather.zrd.json`, and file its Enhanced light under the state's name in
capitals in the lighting tune. In a weather file:

| Key | What it does |
|---|---|
| `ZONE1` `FOG_COLOR` | The haze colour, 0 to 255, which is also the sky's colour along the horizon |
| `ZONE1` `FOG_RANGES` | Where the haze starts and where it is complete, metres, as Original draws it. Enhanced doubles both, its shadows reach as far as its near distance times the lighting tune's `shadow_distance`, and the far distance sizes the repeated map edge |
| `ZONE1` `FOG_ALTITUDE` | The heights between which the haze thins to nothing |
| `ZONE1` `SUNLIGHT_ORIENTATION` | The sun: minus its elevation, then its bearing turned from +z toward +x, degrees |
| `ZONE1` `SUNLIGHT_DIFFUSE`, `SUNLIGHT_AMBIENT`, `SUNLIGHT_COLOR_DIFFUSE` | Original's sun and ambient shares and the sun's colour. Enhanced multiplies the shares by the lighting tune's `sun_energy` and `ambient_energy` |
| `CLOUD_LAYER` | The bottom and top of the scattered volumetric clouds, metres. Their cover and size are the cloud tune's `clouds` layer (`coverage`, `size`) |
| `SKY_ZENITH` | The sky's colour overhead |
| `VALLEY_MIST` | Mist lying in the valleys, four numbers in metres: its top over the river's median water level, the depth below the top over which it thins to nothing, the sight distance inside it, and how far the top wanders up and down. Two optional numbers add a floor layer: its top over the same median level, and how many times the mist's own density it adds at the river, thickening from that top down. It whitens the valley floor's ground kinds, strips and water from above while the sight across the valley at flying height stays the mist's own. A grazing line's mist changes steeply with its end's height, so the mist reads a surface near the ground at the ground smoothed over 96 m, handing over to its true height between 4 and 16 m above it, and the top's wander fades out below the mist's full-density level. Read at their own height, the ground's facets, graded flats, river bed and water would each take their own share, and the wander's noise cells would show on the floor. It wears the haze colour, covers every fogged surface in both graphics tiers, and whitens the dome seen from inside. The forest's litter sheet multiplies the ground after its fog, so it fades out by the same mist share. The canopy surface fogs as the ground under it, so its straight cell edges, lifted to the crowns, take no share of their own. It stands a few metres off the coarse ground, so it frays away crown by crown, in world space, where the mist at its foot begins. The wander's noise hashes its cells as integers, so a cell's corner reads the same from either side. A depth-biased surface reads the mist where it really lies. A world with no river draws none |
| `WIND` | As every shipped weather writes it |

A state file names no `CLOUD_COVER` band, so nothing whites out and no cloud deck draws. The lighting tune files a
state's own values under its name in capitals as the mission key. The cloud tune is the biome's, the same for every
state. Where the volumetric clouds do not draw (Original
graphics, or Volumetric Clouds off), the dome paints a few scattered clouds of its own, fixed to the compass and
kept below the zenith.

## Adding a biome, in order

1. **Agree the reference** (below) with the user before any landform work.
2. **Ground pictures and palette first.** Write `<biome>_ground.py` and show its contact sheet. A wrong palette is
   cheap to fix here and costly once every later shot carries it.
3. **Profile and tiles.** Copy the nearest profile, set its chapter and ground kinds, write `<biome>_tiles.py`, and
   launch `--stage=generated:<biome>,1`. Cost each new shape in tiles before choosing it: a new corner class or seam
   multiplies the guaranteed-solve set, while a world-space field held off pins costs none (the islands' inland
   rise, highlands, cones and pads are fields, and so are the Plains' swell, draws, breaks, butte and mesas over a
   one-class plain, and the ridge-and-valley's parallel ridges over a one-class valley floor). A ragged rim's noise steepens a slope across it: read it at a wavelength well past the shape's
   radius, and check the steepest slope at the 32 m samples, not only A1's 64 m.
   - The profile's `grounds` are the code's five roles (sand, scrub, rock, paved, beach), not the recipe's kinds, so
     rename the recipe's kinds to the roles they take. A kind no role takes yet keeps its file names in the recipe's
     `FILES` until a world layer names it in `grounds` under its own name (the Plains' field kinds). A role the biome
     never lays still needs files: it may name another kind's files or another biome's (the Plains' scrub names the
     drift sand's, their paving the desert's).
   - A ground that is not a natural role (a field, a worked surface) is a world-space layer over a role, not a new
     `GeneratedWorld.Ground`: its own profile group (inert at `seed_share` 0 in the other biomes), its textures as
     optional `grounds` entries the profile names only where it lays them, and its own materials added only on a world
     that lays it, so the other biomes' hashes cannot move. The Plains' survey grid is the worked example.
   - A ground grows Rich ground cover through its own `grounds` entry: `cover` (`grass`, `crop` or `wheat`), with
     `cover_height`, `cover_keep`, `cover_min_saturation`, `cover_rows`, `cover_top_tint`, `cover_top_from` and
     `cover_art_span`. The picks come ahead of the borrowed chapter's, cards only, and a generated
     world grows them unmasked. Cover is render-side, so no hash moves.
     The Plains' wheat and prairie are the worked example (`BiomeProfile.cs` in `docs/architecture/Mech3.md`).
   - The rock role is whatever the steep ground draws. A biome with no rock lowers `rock_slope` and names its steep
     ground's picture there (the Plains' breaks earth past 0.15). The game's rock rule applies only where a field
     carved the ground (hills, highlands, breaks, a butte, parallel ridges), so flat tiles never turn. A rule on whole
     64 m quads draws hard polygons wherever the threshold crosses a gentle slope; the desert hides this because its rock
     lies only on walls steep everywhere. A field that rock should mark in bands names where (`ParallelRidges.Rock`), and
     a high `rock_slope` with ragged `ground_edges` keeps the rest off. A biome whose rock stands as faces in its forest
     turns on `rock_face` (`RockFace`, appalachia's sandstone): the quads at rock are cut finer, the outline frays off
     the quads, a face breaks into uneven ledges with narrow benches of scrub, and open talus with its stones lies below.
   - A landlocked biome still names a beach; keep the land well over `beach_top` everywhere, deepest cut included.
   - A recipe's `OVERLAYS` draw on generators seeded after its groups, so a group added after them moves their bytes.
     Borrow a picture rather than add a group to a recipe that has overlays.
4. **One landform per step.** Each step measures the world against the reference, ends with a montage beside it at
   the same framing (overviews, Enhanced obliques, Rich on and off), and waits for the user's verdict.
5. **Missions.** Check that the world exposes landmarks and pads, add a port, and fly every career job over it.
6. **Prove the other biomes did not move, and measure both machines.**
   - Hash every other biome's worlds on main and on the branch (the Plains, the desert landlocked and coastal, and
     the islands, seeds 1 to 40: each chunk's mesh, the grid, plants, stones and sites, 1,120 lines, as `git log
     --grep="generated-biomes A1"` describes). Expect no line to differ, or explain every line that does by a change
     made on purpose to that biome.
   - Measure frame time at named poses (a valley, a crest, a meadow, a town, the set pieces, a top-down and a banked
     view, a flown leg) under both sky states. The forest's tour rig (`CSVM_DEBUG_FOREST_TOUR`, `GeneratedForest` in
     [`architecture/Mech3.md`](architecture/Mech3.md)) holds each pose under `--freecam --det --perf --no-vsync` and logs
     its GPU time median and 90th percentile, draws and primitives. A fly run (`--fly`) measures the worst frames on a
     route, and only it builds the in-flight `WorldMerge`, so a freecam tour does not show what the merge costs or saves.
   - On the desktop, measure the user's options at the screen's resolution and at 1920x1080, and the Deck's option set
     at the same resolution.
   - On the Steam Deck, run in Desktop Mode, fullscreen on the Deck's own panel (`DISPLAY=:0`), with
     `--ground-cover=cards`. A game launched over SSH in Game Mode runs but is not shown, so it measures nothing the
     player sees. Interleave the builds being compared (A then B, then B then A), at least two rounds each, and compare
     medians, not single runs.

## The reference

- A biome a chapter already shows (the islands over C3) takes that chapter as its reference: its measured numbers,
  its textures, objects and effects, and its look in the montages.
- A biome no chapter shows (snow, forest, canyon) gets a look brief instead, which its first step writes and the
  user signs off. The brief holds:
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
- Every model of ours stands in one catalogue, `CSVM/data/generated_models/`, and any biome may place it. A new set
  is a generator script there on `model_kit` (`docs/tooling.md`, "Coal-town models"), named for what it builds, with
  model and picture names that carry no biome. `GeneratedModels` gives each model a `Spec`, and a model whose picture
  is a baked `<stem>.jpg.bin` draws that atlas and its normal map. Each model needs a wreck, a far stand-in and hit points
  from a comparable chapter destructible before a world places it; `--debug-models=<names>` stands a row of them
  at the first pad for the game shots before any settlement lays them.

## How a biome is built

- Measure the reference first: land height, slope and relief percentiles, cliff-shore share, ground shares, highest
  point. Every step reports a table of now, the previous step and the reference.
- Look is the user's. A number near the reference does not settle a look.
- Borrow from the chapters and decode before building. A volcano, a surf strip or a building comes from the
  reference's own data, read through the existing loaders. Search every naming family before calling a thing absent
  (C3's surf is `shore1`, not `srf*`).
- Every tunable is a profile key, so the biome lab (Shift+F6 under `--freecam`, or `--debug-biome=`) can retune it
  live and save it.

## How a biome looks

- No grid lines in natural areas. A ground edge (beach, rock, crater, forest) never follows the 64 m quads or the
  1 km tiles; it follows the height, the waterline or a noise. Worked ground may follow the quads: the Plains' fields
  snap to quad edges at the true mile, and a field's edge on a tile seam shows nothing because every field texture is
  mapped in world space.
- Natural forms are rounded. Crests, summits and cone tops are broad and smooth, never mesh-faceted pyramids.
- Vegetation covers the land as it does on the reference. Bare rock shows only where the reference shows it (C3: sea
  cliffs and the crater), not on every steep slope.
- Material borders blend. Use a texture's own fade (C3's `crateredge` fades to forest) and draw no overlay band where
  two grounds meet.
- Map a texture the way the reference maps it (a crater radially round its vent).
- Features never stack. A cone keeps off a highland, a field lays over the ground with a maximum, and the map's top
  stays near the reference's highest point.
- With Rich off, the land still carries the reference's sparse plants (C3's palms on its beaches).
- The shore uses the reference's own surf texture and foam width.
- Some features appear on only some seeds (the volcano on about half), so worlds differ.
- Settlements are placed in world space, not as tile objects, on their own seeded stream after the fields
  (`GeneratedSettlements`): generated models laid out on the worked ground's lines, each on a yard of whole quads
  cleared to bare ground, so no field, plant or stone runs under a building. Their counts are a profile group the
  other biomes set to 0.
- A feature group names the kits it is built from, each with a share: `"farm_kits": { "timber_farm_row": 1,
  "timber_farm_ell": 1 }` lays the two as often as each other. A kit is a layout over the catalogue's models with no
  biome in its name (`GeneratedKits`), and each group takes one kind: `settlements.farm_kits`, `base_kits`, `town_kits`
  and `barn_kits`, `coal_towns.kits`, `farms.kits`, `camps.camp_kits` and `hideout_kits`. A group the biome does not lay
  names none (`{}`). An unknown name, a share not above 0 and a group that lays its feature from no kit are refused at
  load. A new kit goes in `GeneratedKits`, and each model it lays states its footprint in `GeneratedModels.Specs`
  (`Foot`). Naming a second kit adds a draw, which moves every world of that biome.
- Features keep off each other through one record, `Grid.Taken` (`TakenGround`), never by one placer naming another. A
  new placer asks it before it takes ground: `g.Taken.Near(p, metres)` with a clearance of its own for the towns,
  farmsteads and barns, and `g.Taken.OnPlot(p, metres)` for the plots of camps, farms and lanes where it runs after
  those. When its pass is done, the `Grid` constructor enters what it laid: buildings as a place (`Places`), ground that
  holds its own clearance as plots (`Kept`), and ways a lane may cross (`Crossed`). A placer keeps its own features apart
  itself and enters nothing it gave up. The survey grid's fields and tracks are in `Survey`, which the valley
  farms, camps and coal towns ask with `g.Taken.Survey.Holds(p, 0f)`, their clearance being inside the plots. Pads, pins, rivers, the rail and yard quads keep their own records, which it asks too.
- Coal towns stand at the rail's sidings (`GeneratedCoalTowns`, the profile's `coal_towns` group, all 0 outside
  appalachia), in world space on their own seeded stream after the settlements: the mine's tipple over the siding,
  its works on the side away from the main line, the depot by the track and rows of company houses along the contour. Their spoil
  heaps are world-space cones and ridges the ground's height reads over the 64 m mesh: a heap's quads are cut into
  8 m cells lifted onto it, so the drawn ground, its collider and every height query come to its point or crest. They
  are kept off the rail's graded strip and every building's ground, and drawn in the profile's `waste` ground, or its
  `yard` where it names none (`appalachia_culm` in appalachia). A biome needs a rail with sidings to lay them, and names
  `grounds.waste` where `grounds.yard` is a farmstead's; a profile without either is refused at load.
- Settlements and section-line tree belts need the survey grid (`fields.seed_share` above 0). The `trees` group names the
  model of each role (`middle_tree`, `outer_tree`, `dead_tree`), so a biome plants its own species.
- Valley farms come after the coal towns (`GeneratedFarms`, the profile's `farms` group, all 0 outside appalachia). Their fields draw the shared field grounds: the Plains' wheat, fallow and stubble pictures and `field_ground.py`'s `field_corn` and `field_hay`, which no biome owns; a profile grows corn or hay by naming the ground and a `fields` share.
  Each farm is a block on a line, cut into strips across it, each turned a few degrees off the
  others. Each strip holds pasture, hay and corn fields where the floor is open, flat and out of the woodlots, kept
  off the water, the rail, pads, rock and the towns. A farmstead stands at the block's upper end with a dirt lane
  down between two strips. Fields are convex plots the ground mesh cuts along their sides, so no field edge follows
  a quad, and the forest keeps out of them and draws fencerows along a share of their sides.
- `farms.lines` names the kinds of line the farms follow, in order (`GeneratedFarms.Lines`), and appalachia names
  `valley_floors` alone. A biome that lays no farms names none (`[]`):
  - `valley_floors` needs `parallel_ridges`.
  - `rivers` needs those and `lines` on the river route.
  - `rails` needs a rail share, on the open route or beside a river. Nothing is farmed along a bridge, a viaduct or a tunnel.
  - `section_lines` needs the survey grid. The farms lie beside the section's track, on the quarter sections
    `fields.pasture_share` leaves open, so a grid that fields nearly all its land leaves them no ground.
  A kind the profile rules out is refused at load. `farms.floor_above` is the height a field may stand over its line's low
  ground, which beside a rail is the land past the earthwork, not the formation. A new kind is one entry in that table.
- The survey grid (`fields.seed_share` above 0) and the valley farms (`farms.farms_max` above 0) are two layouts over one
  set of inputs, and a profile may lay either or both:
  - **Crops.** Both draw a field's kind by the `fields` shares (`wheat_share`, `fallow_share`, `corn_share`,
    `hay_share`, stubble the rest) and its picture and cover from the kind's `grounds` entry. Corn and hay need theirs
    named. Pasture is each layout's own (`fields.pasture_share` per quarter section, `farms.pasture_share` per field).
  - **Yards.** `grounds.yard` is the farmyard of both, and `grounds.waste` a coal town's ground beside it. A biome whose
    coal towns take `grounds.yard` names the valley farms' own in `farms.yard_texture`, with its edge under the same stem
    and `_edge`.
  - **Tracks.** `fields.track_edge` or `roads.texture` names the one picture of every track, lane and road.
  - **Fences.** `settlements.fences` and `farms.fences` stand one at each farmstead of that layout.
  - **Trees.** `trees.farm_belt_share`, `yard_trees_*` and `dead_*` count for every farmstead of either layout.
  - **Fringe.** `farms.fringe` and `fringe_texture` edge a valley field and a camp's dirt. A survey field draws none.
- Code asks what either layout laid through `Grid.LaidAt(x, z)`, and which farmsteads stand through `Grid.Farmsteads`,
  whose yards each have a frame of their own.
- Curved roads are the shared `GeneratedRoads` module, which knows no farm or biome: a caller builds a network of
  nodes and links, and the profile's `roads` block (`width`, `turn_radius`, `junction_radius`, `keep`, `sliver`,
  `texture`) sets how it plans them. Corners round on arcs, a T junction's mouth flares, and a road is cut into convex
  pieces the ground mesh cuts as it cuts a field, its picture running in metres along and across it, so no curve or
  joint shows a seam. The farms' lanes and the coal towns' and camps' tracks are its roads. A town or camp road no
  straight way reaches runs beside the rail and over it square at a level crossing; no road crosses a river, and the
  other biomes carry the block with every value 0.
- Lumber camps and pirate hideouts are laid before the farms (`GeneratedCamps`, the profile's `camps` group, all 0
  outside appalachia). They need no farms: a profile that lays them names `camps.dirt_texture`,
  `farms.fringe_texture` and the roads' width and picture. Two keys name where each looks for ground, `""` where none is laid:
  - `camps.camp_search` is `cut_overs` (the closed forest's, which lie by a rail or a river) or `open_ground`.
  - `camps.hideout_search` is `valley_floors` (needs `parallel_ridges`) or `open_ground`.

  `open_ground` works in every biome. It tries points all over the map in a seeded order, as the base pads do, and takes
  dry ground off pads, landforms, fields, the rail and everything standing. How many worlds find room depends on
  the land: raise `strip_cut` and `strip_grade` for hills, and lower `hideout_keep` and `hideout_remote` for a small or a
  settled map. A lumber camp on open ground has a track to the rail where one lies within `track_reach`; with no rail or valley
  floor that near it has none. A search the profile rules out is refused at load.
- In appalachia a lumber camp stands below a cut-over on the nearest ground that levels, its yard in packed dirt
  (`appalachia_strip`), and a dirt track runs from it to a valley floor or the rail; the fields keep off the track and the
  valley lane crosses it. A hideout stands at a dead mine near a quiet valley's end, away from the towns, the rail and
  the lumber camps, beside a dirt landing strip whose ground is levelled a quad's diagonal past its edges, so the 64 m
  mesh draws it exactly flat. A grove stands close round the buildings, no farm or track lies within 600 m, and clumps
  of trees stand over that quiet floor; the forest clears the strip and its departure runs. The dirt wears into the
  meadow at its sides. A strike can name a hideout, which the sites offer as a pirate base with its strip, turned so
  its take-off end is the one whose departure the ground rises least over. The strike's reserve starts on that strip
  ([`career-mode.md`](career-mode.md) "Flight data").
- Rivers and creeks are world-space lines (`GeneratedLines`, the profile's `lines` group), planned on their own
  seeded stream over the ridge field before the heights solve. A line regrades its valleys and cuts its gaps into the
  field, then carves a bed the 64 m mesh can show. Its water is its own ribbon drawn over the ground in the bed and
  bank textures, never painted ground quads. Its width swings (`width_swing`, `width_metres`) so wide shallow reaches
  alternate with narrow pools. The water over it is its own flowing surface (`GeneratedWater`): its
  edge past the bed (`water_edge_metres`, `creek_water_edge_metres`), its shelf and gravel bars (`shelf_share`,
  `bar_share`) and its speed in pools and rapids (`pool_speed`, `rapid_speed`) are in the same group, a collider the
  plane, bullets, AI and altimeter read as the sea. The other biomes lay no river or creek; the Plains and the desert use
  the group for an open rail alone, and the islands carry it inert.
- A rail line is a second kind of line (`GeneratedRail`, the `rail_*` and `siding*` keys in `lines`), laid once the
  beds are carved: beside the river at `rail_clear` metres off its water, `rail_above` over it, through each gap on its
  bench on the wall side, held to `rail_grade` and `rail_radius`. Its earthwork cuts and fills the coarse ground toward
  the grade but keeps off every line's water, so it never dams one; a ribbon (`GeneratedTrack`) carries the exact grade,
  the track picture, earthwork skirts and a telegraph pole line, and each creek it meets takes a plate girder bridge.
  The line crosses the river once, near a gap, on a stone viaduct (`Viaducts`). Its site is planned from the river
  where the river runs nearly straight. The deck crosses as squarely as the approach curves allow, two to seven
  45 m arches with both abutments 10 m off the water, level 30 m or more over it. It is built from `SetPieceKit`'s
  pieces, and the drawn track's ribbon runs across its deck. On about two seeds in three the line takes a tunnel through a ridge nose where the
  river loops (`Tunnels`). Where the ground covers the large bore, the span is built from `SetPieceKit`'s portals and whole 24 m linings, which carry the track; each portal stands at the end of a cutting between its wing walls, and the ridge closes over the bore behind it. A Balmoral passes with 6.4 m a side and 12.6 m under the crown. Elsewhere it stays a recorded span with no track. The sidings are recorded with place and heading for later placers. Each siding leaves the main line at a
  switch at both ends, its diverging rails drawn over the shared ballast. Trees and stones keep off it through `OnBed` and `Near`, the map draws it, and its collider is ground.
  Every rail runs on through the border block to the grid's edge. It meets the block's mirror square and level, so the
  map edge shows it continuing as its own image. The river's rail is carried on beside the river; where the ridge field
  rounds the fold it is laid where the rounded ground shows its folded place, its bends eased to `rail_radius` where
  a river crosses the block aslant. The earthwork skirt draws no triangle wholly
  under the ground, which its 16 m chords would push up through the 64 m ground's creases as pale patches.
- The Plains and the desert lay a rail with no river (`rail_route` `open`, `RailRoute`) on about two worlds in three
  (`rail_share`, seeded per world); a world without one keeps its ground exactly. The line joins two opposite map edges
  on long tangents and broad curves (`rail_curve`), round pins, large pads and the sea, rides each wash floor on a girder
  bridge and spans deep ground on a stone viaduct where the land forces one, straight and level, its arches springing over dry ground; a span the course curves over is relaid straight, and a course no relay straightens lays no rail. A profile with `rail_bends` (the Plains,
  3) bends a straighter course: two or three seeded waypoints on alternate sides, each moved to cheaper ground within
  500 m, kept only if every curve holds `rail_radius`; the sidings lie on the tangents between. A course that needs more than 1.2 km of
  viaduct and tunnel inside the map, or a viaduct anywhere deeper than the kit's piers reach, lays no rail. Its sites come after it: pads,
  fields, settlements and ground sites keep off its earthwork. Each biome names its own track picture and shoulder tint
  (`rail_texture`, `rail_skirt`): cinder and weeds on the Plains, bleached stone and drifted sand in the desert.
- Trees a chapter has no card for are generated models placed on the worked ground's lines at render time
  (`GeneratedTrees`), outside the deterministic world, so they cannot move a hash. They show with Rich off too,
  as a chapter's original trees do: the far stand-in at every distance, the near model inside the 3D Scenery band
  with Rich on. They are never solid, as no tree card is.
- A closed forest over a whole world is the profile's `forest` group (`ForestCover`, drawn by `GeneratedForest`),
  render-side like the trees. To give a biome one: build its species with a generator that writes a model folder and
  its `palette.json` (`appalachiatree.py` is the worked example), bake each species' stand-in with `impostors.py`
  and the canopy picture with `canopytile.py`, then set `models` to the folder, `floor` to the `generated_ground`
  picture that darkens the ground under the trees, and `seed_share` above 0. The profile is refused without either name. The mask's
  keys say where the forest closes: `open_below`, `slope_lift` and `floor_window` (height over the valley floor),
  `fray_metres` and `fray_depth` (the edge), the woodlot, fencerow and riparian keys (the open floors), and the
  clearance keys round the lines, the rail, its sidings and spans, the pads, the pins and the rock. Survey fields and
  tracks, settlements with a barn's approach, coal towns, camps, farms, washes and the beach clear without a key.
  Flat country has no height over a floor to close the forest by: raise `woodlot_share` and `woodlot_metres` there, which
  stand it in patches of their own, or set `open_below` far below 0 for a forest everywhere. Cut-overs lie on slopes, so
  flat country gets few and its lumber camps look for `open_ground`. The biome's own plants (`plants`) thin by the
  forest's cover, and a shelterbelt stands only where the cover is under a half. The per-word lists
  (`hero_metres` to `sheet_metres`, one entry per 3D Scenery word, Off first) set its cost. `hero_fade` and `mid_fade`
  give, per word, the share of a tier's reach where its trees start to hand over to the next tier, `hero_dither` and
  `mid_dither` the share of that band one tree fades over, `card_saturation` the stand-ins' saturation, `thin_widen` how far a thinned stand-in widens to fill the gaps, and the forest
  distance lab (Ctrl+F9) tunes them all in flight; Off must still read as
  forest from a plane, since it is the Deck's default. The other biomes carry the group inert, every key 0.
  A stand-in no tier takes over from (one the thinned tier drops, or a tree of the last tier at the forest's end band)
  shrinks away over its band instead of dithering, since a dither with no tree behind it reads as a stipple. A kept
  stand-in takes the dither cells its predecessor gives up, so the same tree stays whole across the switch. Its ground
  darkening (the litter) builds its material with the forest, behind the load screen.
- The ground's far version is per 3D Scenery word (`ground_edges`' `far_metres` and `edge_metres`, Off first, 0 draws
  the tile whole). Past `edge_metres` from its middle a tile drops its edge overlays (edge strips, talus, bank mud,
  field fringes), and past `far_metres` the core and the map edge's copies draw a far mesh with the ground's kinds,
  fields and outlines but no ledges, fine rock cuts or overlays. Appalachia's Off sets 1,500 and 1,700 m, which saves
  0.3 to 0.6 ms a pose on the Deck. A tile with a far mesh stays out of the in-flight `WorldMerge`, since it hands over
  at its own distance.

## What a biome offers missions

- Landmarks a mission can name (a volcano, or a grain town's timber elevator), exposed read-only from the solved world.
  Each gets a circuit route a patrol flies: a ring round the volcano's foot, or 500 m round the elevator, joined to the
  nearest lane (`GeneratedSites`).
- Lanes a patrol flies. By default they are the tiles' path pieces, each point `lane_clearance` over the highest ground
  near it. A profile with `valley_clearance` above 0 flies a world with valley lines down its valley floors and through
  its water gaps at that height over the floor, below the crests (`GeneratedSites.ValleyPaths`). A waypoint patrol's
  legs then keep to those lanes. A built viaduct and each tunnel portal are landmarks with a circuit joined to the nearest
  valley lane, and their works a site a strike names. The zeppelins keep the tile lanes and fly level over the ridges.
- A sortie's own loop. A generated catalogue carries a loop builder (`SiteCatalogue.Loop`), and
  `MissionGenerator.WithLoop` builds a ring named `gen_loop` round a strike's, ground defence's, patrol's or escort's
  centre with a landmark circuit's rules, linked to the lane point within 3 km whose link flies lowest. A loop that
  would fly higher than every lane is not built, and the sortie flies the catalogue's routes. It needs no profile key,
  so every generated biome's sorties fly one.
- Settlements a strike or a ground defence can name beside the pads (`SiteCatalogue.Settlements`), drawn on their own
  `settlements` stream so a biome without them draws as before. A coal town counts as a town. A strike draws a pirate
  base, a town or the pads, each as likely; a ground defence a town or the pads. A struck pirate base's own generated models are the targets, put on the
  enemy team for that sortie only; a town holds the sortie's placed buildings (a medium pad's count) in its back lots,
  the town's own buildings staying scenery.
- Its own sortie models, named in the profile's `sortie` group (#470). `battery` is a generated model with a gun rig
  that a strike's or a ground defence's flak battery stands as, its gun bound by the chapter AA gun's gunner, and its
  presence buys flak over a borrowed chapter that ships no gun. `dump` maps each supply dump part (`crate_stack`,
  `crate`, `tent_wall`, `tent_bell`) to the biome's own model, the layout spacing each by that model's footprint. A
  biome that names none, `"sortie": { "battery": null, "dump": {} }`, places the shared tents and crates and the chapter's
  gun, or no flak where the chapter has none. A new sortie model goes in `GeneratedModels.Specs` (a battery with a
  `Gun` rig matching its file's `turret`, `gun` and `firepoint` empties, a dump part with its footprint, `Foot`).
  Appalachia's are in `data/generated_models/sortie.py`.
- Flat pads for bases in three sizes: small and medium field pads (60 m and 170 m radius) levelled in world space, and
  a large pad that is the 2 x 2 `base-flat` set piece. The profile's `pads` group sets their counts; natural flats
  count too, such as a dormant caldera's floor or a cone's top.
- A pinned set piece (the airfield) stays level: every field is held off pins.
- A river a mission can follow: its course, water height and width (`GeneratedLines.River`, `At`), the water gaps
  it passes with the bench left for a rail (`Gaps`), and its narrowest valley reach for a dam (`Narrowest`). A dam
  floods a level lake behind it (`Flood`), read back by `Lakes`, `LakeAt` and `WaterAt`; `--debug-lake` shows one.
- A rail line a mission can follow or strike: its course and grade (`GeneratedLines.Rail`), its creek and wash bridges,
  its sidings with place and heading (`Sidings`), the built viaducts and tunnels with their pieces.
- A port flying the biome (`career_ports.json`): Barstow the desert, Waimea the islands, Amarillo the plains, Bluefield the ridge-and-valley. Its board
  offers only the biome's contracts, and every other port of its region adds one about every sixth offer. Its region is
  one of the existing `CareerRegion` names, the nearest on the map; its nation is the atlas polygon it stands in, a
  `Nation` faction of `career_factions.json` (appended, since the table's order is its draw order; a new row still moves pinned employer draws); its `dear`
  and `cheap` are `GoodsKind` names for its real trade, a new kind appended to the enum, and each of its `cheap`
  kinds is some other port's `dear`. Every job the borrowed chapter flies flies over the biome; a probe of
  each from the port's board, and a base defence at the port, is the check of step 5.

## A biome from a look brief

A briefed biome has no chapter to measure against, so the user's eyes settle every look, and most of the work is
rounds of montage and verdict after each step's first version lands. Plan for those rounds.

### Lessons

- **Numbers frame the land, the user judges the look.** Real elevation data sets the relief targets and keeps the
  landforms honest (the Plains measured ten times flatter than C2). Nothing measured settled a single look question.
- **Show every montage at the framing the user flies.** Include low obliques at 30 to 150 m, a wide view, and Rich on
  and off. Name each shot's pose so the user can fly to it with `--fly`/`--freecam` and `--pos`.
- **The 64 m quad shows wherever a natural edge follows it.** Gravel yards, the prairie round a settlement and
  partial patches all read as squares until their outline was a noise field. A box-filtered share of the quads,
  wobbled by two noises at different wavelengths, with an edge overlay fraying it further, removes the squares. Only
  worked edges cut clean (a field's side, a track).
- **Run the land into a clearing, never cut one.** A cleared area round a settlement showed as a square of
  another ground, however its edge was noised. Fields running in up to a noisy margin round the yard removed it.
- **A man-made boundary reads better as a built thing.** A farm's yard edge held square at a field reads right once
  a fence stands on it, open at the lane. A ragged gravel edge looked wrong there.
- **Regular patterns shimmer.** Painted rows with a fixed period beat against the screen and the mips, worst on
  bare ploughed ground. Lay rows by eye: let them wander, jitter in spacing and break, average them across a period
  in the lower mips, and fade a card layer card by card across a band. A layer faded at one distance shows as a
  stripe.
- **Vary anything repeated, without drawing more.** Farm plans, painted elevator names and dump layouts are picked
  from a hash of position and seed, so the settlement stream draws no more numbers and no other world moves.
- **A placed thing stands on one ground.** A dump or yard whose footprint straddles gravel and prairie, or a
  field's edge, looks misplaced. Nudge it onto one ground after the placer runs.
- **Size a set piece for the largest plane that uses it.** The fly-through barn was first sized for small planes,
  and a larger plane crashed in it.
- **Check what the borrowed chapter brings.** C2's palms came with its vegetation and had to be dropped
  (`plants.drop_models`), and a borrowed mission can bring its own movers (#466).
- **Rule out the rig before calling a regression.** A one-frame suite capture drew an elevator as a blob that a
  freecam launch drew correctly. "The crops are gone" turned out to be the user's Ground Cover option set to `shells`,
  which draws no wheat. Read the user's options and confirm in a live launch first.
- **Measure the Deck per change, at named poses.** After a layout change the same pose frames different content, so
  report a delta as what the spot costs now, not as one object's cost.
- **New noise gets its own generator.** A ground recipe's or placer's added draws run on their own seeded streams,
  so the other biomes' pictures and hashes keep their bytes.
- **Build machinery as a profile group a later biome turns on.** The line layer, the inland water, the forest cover,
  the sky states, the roads and the sortie models are each a group every profile carries, inert at 0 outside the
  biome that needs it. The rail reached the Plains and the desert as a profile edit and a route kind, and a new
  biome's roads are a `roads` block over the shared `GeneratedRoads` module, not a copy of the farm lanes.
- **Give every sortie a route near its target.** A strike, ground defence, patrol or escort flies a `gen_loop`
  (`SiteCatalogue.Loop`, `MissionGenerator.WithLoop`), and each landmark carries a circuit joined to the nearest
  lane. A biome adds landmarks and lanes; the loop comes free.
- **The far ground decides the Deck's budget.** The ground draws about a third of a desktop frame at a valley pose,
  every map-edge copy included. Set `far_metres` and `edge_metres` for the Off word before cutting the forest
  further.
- **Measure what the player flies.** A freecam tour holds the poses steady but builds no in-flight `WorldMerge`,
  so a change that bears on the merge (a far twin leaves its tile unmerged) is measured on a `--fly` route too.
- **End a tier by shrinking, not dithering.** Where no tier takes over (a thinned stand-in, the last tier at the
  forest's end), a dither reads as a stipple close to the camera. Shrink the tree away over the band, and let a
  kept tree take the dither cells its predecessor gives up.
- **Build every material behind the load screen.** A texture first decoded, mipmapped and uploaded when the first
  cell needing it lands costs one 38 to 45 ms frame in flight. Build it with its layer at load.
- **Measure the Deck in Desktop Mode, on screen, in interleaved rounds.** A game launched over SSH in Game Mode
  runs but is not shown. Single runs differ by up to 1 ms at a pose, so compare medians over A-B and B-A rounds.

### The Plains, the worked example

- **Brief.** Thirty-two public-domain FSA photographs and aerial views of the survey grid, and 12 km windows of
  USGS 3DEP elevation over rolling Kansas and the Panhandle breaks. Both are kept in `.scratchKeep\plains-brief\`,
  outside the repo. The user's verdicts doubled the swell and kept the butte small.
- **Ground.** Eight pictures with row variants, judged on a contact sheet first. Young wheat was muted toward the
  prairie's olive. The rows were later laid by eye to end the shimmer.
- **Land.** One plain tile class under world-space fields: the swell, dry draws, breaks, a rare butte and mesas.
  The survey grid snaps to the 64 m quads at the true mile, and its tracks are an edge overlay.
- **Models.** A Blender generator for the farm, town, barn and pirate-camp models, each with a wreck and a far
  stand-in. Their destructible definition is built in code.
- **Settlement.** Settlements are placed on the grid by their own seeded stream. Yards got organic gravel
  outlines, fields run in, farm fences, cattle pens and varied dumps. Shelterbelts and yard trees are render-side
  models.
- **Cover.** Wheat cards on a texture-space lattice that turns with the field's rows, thinned card by card over 40
  to 120 m.
- **Missions.** Elevators are landmarks, and towns and pirate bases are sites. Amarillo's port trades grain,
  cattle and helium, and every career job was flown over the biome.
- **Verdict rounds.** The yard edges took five rounds. The shimmer took three. Every model and mission site
  passed in one or two.

### The ridge-and-valley, the second worked example

- **Brief.** Forty-four public-domain or CC0 pictures and thirteen 12 km windows of USGS 3DEP elevation over the
  Pennsylvania and Virginia ridges, kept in `.scratchKeep\appalachia-brief\`, outside the repo. No chapter lends a
  seen model: trees, buildings, the flak battery, the sortie's dump and the effects are generated.
- **Land and lines.** Parallel ridges over a one-class valley floor, a river and creeks as world-space lines with
  their own water, and a rail beside the river with a viaduct at a gap and a tunnel on about half the worlds.
- **Forest and sky.** A closed early-autumn forest in tiers over a canopy surface, and two sky states, a hazy
  afternoon and a morning with valley mist, each its own weather file and lighting entry.
- **Settlement and missions.** Coal towns at the rail's sidings, valley farms on curved roads, lumber camps and
  hideouts with a landing strip; valley lanes, set-piece circuits and per-sortie loops; Bluefield's port.
- **Verdict rounds.** The mist took five rounds, the farms four, the embankment six. The other biomes stayed
  unmoved except where a change was meant for them (the rail, the edge-strip fix).
- **Cost.** On the desktop at 5120x1440 with the user's options the poses cost 6 to 8.3 ms of GPU time. On the Deck
  under Off they cost 10 to 17.3 ms in the afternoon and 11.8 to 19.1 ms in the mist; the meadow and the town stay
  over 16.6 ms.

### Brief template

```markdown
# <Biome> look brief

## The land in the user's words
<one paragraph: era, region, what a pilot sees from 300 m>

## Decisions
| # | Question | Decision |
<palette, relief, water, buildings, plants, density, borrowed chapter, port and goods, what is out of scope>

## Target numbers
Source: <dataset, licence>, <windows and spacing>, the definitions the desert and island tables use.
| Reference | Slope p50/p90/p99 | Relief 512 m p10/p50/p90 | Peaks p50/p90 | Highest over lowest |
Targets per landform: <amplitude and wavelength, depths, widths, seed shares, highest point>
Ground shares: <per ground, measured or decided>

## Pictures
<numbered list with source and licence; kept outside the repo; struck by the user before sign-off>
Shapes with no picture are judged against the descriptions here: <list>

## Sign-off
<the user's verdicts on the brief's open questions>
```
