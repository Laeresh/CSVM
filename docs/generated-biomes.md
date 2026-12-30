# Generated biomes

A generated world is laid from a biome and a seed (`--stage=generated:<biome>,<seed>`). Four biomes ship: `desert`
over C2, `islands` over C3, `plains` over C2 and `appalachia`, the ridge-and-valley, over C2. A biome is its land, its
sky and the features it turns on. The features (farms, towns, camps, forest, rail) are shared: one placer lays each,
knows no biome, and runs where a biome's profile turns it on. This page lists the features and what each needs, then
how to add a biome, how its look is judged and what it owes the missions. The code is described in
[`architecture/Mech3.md`](architecture/Mech3.md) (`BiomeProfile`, `GeneratedWorld`, `ParallelRidges`, `TileSolver`) and
[`architecture/Session.md`](architecture/Session.md) (`GeneratedSites`, `SiteCatalogue`, `MissionGenerator`). The
career's view of generated worlds is in [`career-mode.md`](career-mode.md).

| To do | Read |
|---|---|
| Give a biome a feature another one has | [Shared features](#shared-features) |
| Add a biome | [Adding a biome, in order](#adding-a-biome-in-order) |
| Add a feature no biome has | [Adding a shared feature](#adding-a-shared-feature) |
| Judge or tune a look | [How a biome looks](#how-a-biome-looks), [A biome from a look brief](#a-biome-from-a-look-brief) |

## What a biome is

A biome is files, with no code list to edit: `BiomeProfile.Known` finds every `<biome>_profile.json`.

| File | What it holds | How it is made |
|---|---|---|
| `CSVM/data/generated_tiles/<biome>_profile.json` | Every runtime value: the borrowed chapter, ground kinds and their textures, sea layouts, surf, hills, fields (ridges, parallel ridges, lines, volcanoes, reefs, jungle, pads), the shared features, plants, stones, map, its sky states (a name and a time each), its weather kinds and their weights | Written by hand, retuned in the biome lab |
| `CSVM/data/generated_tiles/<biome>_tiles.py` | The landforms: corner classes, seam crossings and profiles, interior features, ground rule, weights, objects, paint | Written by hand on `tile_core.py`'s interface (its docstring lists the names) |
| `CSVM/data/generated_tiles/<biome>.json` | The tile set the solver lays | `python <biome>_tiles.py` |
| `CSVM/data/generated_ground/<biome>_ground.py` | The ground pictures' recipe: `BIOME`, `SEED`, `GROUNDS`, `RELIEF`, `PALETTES`, `EDGE`, `GROUPS`, optional `ROWS` and `ROW_FADE` | Written by hand on `ground_textures.py` |
| `<biome>_*.png.bin` and `hd/` | The ground pictures, 256 px and 1024 px | `python <biome>_ground.py` |
| `CSVM/data/generated_tiles/<biome>_lighting.json` | The biome's Enhanced lighting tune, in `lighting.json`'s form under the biome's name in capitals | Copied from the borrowed chapter's entry, retuned in the lighting lab, which saves here |
| `CSVM/data/generated_tiles/<biome>_cloud_shadows.json` | The biome's cloud shadow and volumetric cloud tune, in `cloud_shadows.json`'s form under the same key | Copied from the borrowed chapter's entry, retuned in the cloud lab, which saves here |
| `CSVM/data/generated_tiles/<biome>_<state>_weather.zrd.json` | One weather state the profile's `sky.states` names: fog, sun and Original light in a chapter weather reader's keys (unzbd's JSON form), plus `CLOUD_LAYER`, `SKY_ZENITH` and `VALLEY_MIST` | Written by hand |
| `career_ports.json` row, its trade goods (`dear`, `cheap`) among its fields | A port whose board offers the biome's contracts | Appended, so saved port indices stand |

Every profile key is required except the optional pictures in `grounds` (the field grounds, `yard`, `waste`) and the
three tree roles. A group a biome does not use gets values that lay nothing, in every other profile too, so a new group
never changes an older biome.

### A biome's sky

No generated biome reads the shared `lighting.json` or `cloud_shadows.json`: its two tune files are its own, and
the shared tables hold chapters only. Each entry of `sky.states` is a `name` and a `time`, one of `dawn`, `day`, `dusk`
and `night`. A state draws its own weather file and a dome built from it (`BiomeSky`) in place of the borrowed
chapter's weather and dome, in Original and Enhanced graphics. Every biome lists four states, one per time:

| Biome | `sky.states`, in order |
|---|---|
| `appalachia` | `afternoon` (day), `mist` (dawn), `dusk`, `night` |
| `desert` | `haze` (day), `dawn`, `dusk`, `night` |
| `islands`, `plains` | `day`, `dawn`, `dusk`, `night` |

Several states may share a time, the first listed being that time's default (`SkyTune.Default`). `Parse` refuses an
empty or repeated name and a list with no day state, and `BiomeProfileTests` fails a biome that lists any state but
not all four times. A stage flies the default day, or the state `--sky=<state>` names. A career contract rolls a time
and then one of that time's states ([`career-mode.md`](career-mode.md), "Time of day"), and a scenario flies its
author's time. A biome whose `sky.states` is empty would draw the borrowed chapter's weather (the install's
`weather.json` of the borrowed mission) and its dome; no shipped biome does.

A state is night by its time, whatever its fog colour, and stays night with the volumetric clouds on. A night state's
dome draws a moon where the sun would stand, a mottled disc 7.5 degrees across (as wide as the original's moon card),
and stars; the light falls from the moon, and no lens flare draws. A dusk or dawn state
draws a third of the decoded sun glare (`SkyStage.GlareOf`), so the low sun's colours show; a day state and every
chapter draw it whole. Night keeps the fog range its file authors in Enhanced graphics, where a day state's is doubled,
and its fog colour must stay under the night key (a luminance of 0.25), every other time's over it.

Under a `dusk` or `night` state the houses that have window panes (the Plains town's and farms', the farmhouses and camp houses,
the coal towns' houses, store, church and depot) light some of their windows in C5's yellow and orange, seeded by where
they stand. The panes draw to 500 m, and a glow point per lit window carries the house out to 5 km. A derelict
house has no panes and stays dark. The Plains' farm fences darken with the trees. The street
lamps along a Plains town's and a coal town's main street, and in a coal town's store line and other house rows, stand
by day too, and under a `dusk` or `night` state their glass glows a pale electric yellow and each lights a pool of
ground about it, a pool that fades out between 350 and 650 m from the nearest viewer while the glow carries on. The
ground within 24 m of a lamp is cut to an 8 m grid with a corner under the lamp (`GeneratedWorld.LampCell`), since
Original graphics reads a point light at the ground's corners alone. Each
Appalachia lumber camp and hideout and each Plains pirate base stands one such pole lamp by its tents or cookhouse. A
struck airfield's runway shows a row of edge light glow points down each side, 64 m apart, under a `dusk` or `night`
state only; they light no ground. Its control tower lights every window then, as it is manned wherever it stands, and a red
obstruction light on its mast, which lights no ground either. A harbour lights its street lamps, some of the windows
of its sheds, cranes, ships, quarters and offices, and a green light on its pier's end. A fort lights its pole lamps and some of its barracks' windows. Apart from an airfield, a fort and a
harbour, the desert and the islands light nothing on their ground. A race course over a generated world holds its gates
lit at dusk and, dimmer, at night (`CourseVisuals.LitFloor`); over a chapter they are drawn as by day.

To add a state, add its name and time to `sky.states`, write `<biome>_<state>_weather.zrd.json`, and file its Enhanced
light in the lighting tune as `"<STATE>": { "ZONE1": { ... } }`, the state's name in capitals. It sits over the biome's
own top-level `ZONE1` block and holds only the fields that differ; a state with no block flies that base. Night and
dusk need the tune's `vegetation_light` under 1: at the unshaded trees' gain alone a forest clamps near white,
brighter than the ground. A night state also wants a
dark `cloud_r`, `cloud_g`, `cloud_b` in its `clouds` layer, since the volumetric clouds are lit by daylight presets. In a
weather file:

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

A state file names no `CLOUD_COVER` band, so nothing whites out and no cloud deck draws. The cloud tune is the
biome's, the same for every state. Where the volumetric clouds do not draw (Original
graphics, or Volumetric Clouds off), the sky is clear until a weather kind lays cover
([A biome's weather](#a-biomes-weather)): the dome draws no clouds of its own.

### A second sky in a time

A time may hold more than one state, a misty dawn beside a clear one. Cloud, rain and dust are not states: they are
weather kinds laid over whichever state flies ([A biome's weather](#a-biomes-weather)).

1. Append `{ "name": "<state>", "time": "<time>" }` to `sky.states`, after the time's present state. The first state
   of a time stays its default: a stage flies the day's default and a scenario its time's, so a state listed ahead of
   the default changes what every stage or scenario of that time flies. Keep the order of the entries already
   listed, since the career picks a state within a time by its place among that time's states.
2. Write `<biome>_<state>_weather.zrd.json` and the state's block in the lighting tune, as above.
3. Add the state to the sky lists `BiomeProfileTests` pins.

The career rolls the time on its own draw and then picks evenly among that time's states on a second
(`ContractModifiers.SkyOf`), so a new state moves no contract's time. Offers of that time split between its states,
an open offer included. The board and the briefing name the time and never the state, and the fee and skull read a rolled
night, a chapter's weather and the weather kind, so a second state pays nothing of its own.

A dark day state breaks two rules. Its fog colour would fall under the night key, and the shaders' own night test
(`csky_night_fog` in `shaders/csky_atmosphere.gdshaderinc`) reads the fog colour alone: under Enhanced it darkens the
fog volume cards, the C5 city models and the chapter clutter's night fog. The rig decides night by the time mark, so
such a state needs that mark fed to the shaders (a global parameter) before it can ship.

### A biome's weather

A weather kind is laid over the state that flies, at any time of day and in both graphics modes. The kinds are
`clear`, `light`, `medium`, `heavy`, `rain`, `storm` and `sandstorm`. What each does to the fog, the light, the cloud
cover, the wind and the fall is one record per kind in `CSVM/data/weather_kinds.json`, shared by every biome
(`WeatherState.Overlay` reads it). A biome's author sets three things, all in the profile's `sky` group.

| Key | What it does |
|---|---|
| `sky.weather` | The kinds the biome has, each with its weight in a career contract's roll. The list is what `--weather=`, the scenario editor and the career choose from, in file order |
| `sky.dust_colour` | The sandstorm's dust, red, green and blue from 0 to 255. `null` on a biome that lists no sandstorm |
| A state file's `CLOUD_LAYER` and `ZONE1` `FOG_ALTITUDE` | Where the cover, the rain and the dust stand, below |

`Parse` refuses a `sky.weather` that names a word that is no kind or names `authored` (a chapter's default), that
leaves out `light`, that holds a weight below zero, or that lists `sandstorm` beside a `dust_colour` that is not three
numbers. Both keys are required, as every profile key is.

- **The default is `light`** and no key moves it. `light` is the state as its files author it, so its record is empty
  and a sortie that names no weather looks as the state does alone. Under `light` the volumetric clouds draw the cloud
  tune's scattered clouds, and where they do not draw the sky has no cloud.
- **The weights** are whole numbers and need not sum to anything. A contract's seed draws a number under their sum and
  walks the list in file order (`ContractModifiers.OverlayOf`), so a changed weight, a new kind or a new order moves
  what an open contract rolls. A kind weighing 0 is never rolled and still flies from the flag and the scenario
  editor. Appalachia and the islands weigh clear 35, light 20, medium 15, heavy 10, rain 13 and storm 7. The plains
  and the desert weigh the same four covers and sandstorm 20.
- **Cloud cover, rain and a storm stand in the state's `CLOUD_LAYER`.** `clear` draws no cloud. `medium` thickens the
  scattered clouds, and `heavy`, `rain` and `storm` close a deck over the layer. Where the volumetric clouds do not
  draw, every kind over `light` draws its cover as cloud cards in the same layer (`CoverPuffs`). Rain falls under the
  layer and ends in the deck at its floor, gone 150 m over it (`WeatherState.RainIntoCloudM`), so none shows between
  the heads. The layer's top is the height under which rain and a storm shorten AI sight
  (`WeatherState.WeatherCeiling`). A storm's bolt drops from 120 m over the layer's floor.
- **A sandstorm stands in the state's fog band.** The dust is full below the bottom of `ZONE1` `FOG_ALTITUDE` and gone
  at its top, both times the record's `fog_altitude` (`WeatherState.DustLayer`). The plains' 700 to 1400 m at 0.7 is a
  layer from 490 to 980 m, and the desert's 600 to 1400 m one from 420 to 980 m. A sortie that starts under the top
  starts in the dust, and a pilot over it is in the state's own light with full sight. To move the layer, move the
  band in every state file of the biome, which also moves where that state's own haze thins.
- **The dust colour** is the fog colour inside the layer by day, at dawn and at dusk. A night state takes the dust's
  hue no brighter than its own fog, so it stays under the night key.

A kind pays, shortens sight and is named on the board as [`career-mode.md`](career-mode.md) describes under "Weather";
none of that is set per biome.

## Shared features

### The features

Each row is a profile group. "Turned on by" is the key that lays the feature at all; the group's other keys size it.
Copy the values from the biome in the last column.

| Feature | Turned on by | Needs | Tuned in |
|---|---|---|---|
| Survey grid: fields, crops and tracks on section lines | `fields.seed_share` above 0 | Open, gentle ground (`max_slope`, `bed_above`), the field grounds in `grounds`, a track picture | Plains |
| Settlements: farmsteads, grain towns, pirate bases, fly-through barns | `settlements.farms_per_section`, `towns_max`, `bases_max`, `barns_max` | The survey grid, a kit for each kind laid, `grounds.yard` | Plains |
| Tree belts and yard trees | `trees.belt_share`, `farm_belt_share`, `yard_trees_max`, `dead_max` | The survey grid for `belt_share`, a farmstead of either layout for the rest, a model for each role the counts need | Plains |
| Fences | `settlements.fences`, `farms.fences` | Farmsteads of that layout | Plains |
| Tumbleweeds rolling downwind about the camera | `tumbleweeds.count` above 0 | A model in `tumbleweeds.folder` and `model` | Plains, desert |
| Valley farms: blocks of strip fields with a stone farmstead | `farms.farms_max` above 0 | A line to follow (`farms.lines`), `farms.kits`, the field grounds, a yard, `farms.fringe_texture`, `roads.width` and a track picture | Appalachia |
| Roads: lanes, camp tracks, coal town roads | `roads` | Farms or camps, whose roads they are | Appalachia |
| A dirt road from the harbour to the nearer fort or ruin | `roads.width` above 0 | A harbour, a fort or a ruin, and a track picture | desert's coast and islands, where the ground lets one through |
| Level crossings: section tracks carried over the rail | `roads.width` above 0 | The survey grid and an open rail (`lines.rail_route` `open`) | Plains |
| Coal towns | `coal_towns.towns_max` above 0 | A rail with sidings (`lines.sidings_max`), `coal_towns.kits`, `grounds.waste` or `grounds.yard` | Appalachia |
| Lumber camps | `camps.camps_max` above 0 | `camp_search`, `camp_kits`, `camps.dirt_texture`, `farms.fringe_texture`, `roads.width` and a track picture | Appalachia |
| Pirate hideouts with a landing strip | `camps.hideouts_max` above 0 | `hideout_search`, `hideout_kits`, and the same pictures | Appalachia |
| Closed forest | `forest.seed_share` above 0 | `forest.models`, a tree set, and `forest.floor`, a ground picture | Appalachia |
| Rail with bridges, viaducts and tunnels | `lines.rail_share` above 0 | Nothing on the `open` route; a river on the `river` route | Plains, desert, Appalachia |
| Rivers and creeks | `lines.seed_share` above 0, with `lines.rail_route` `river` | `parallel_ridges` | Appalachia |
| A river down the breaks | `lines.river_source` `breaks` | `breaks`, and an open rail or none | Plains |
| A road between the towns, with streets in them | `fields.town_road`, its picture's name | The survey grid, towns, and the picture with its `_street` and `_junction` | Plains |
| Section tracks down through the breaks, fording the river | `breaks.crossing_share` above 0 | The survey grid, `breaks` and `breaks.crossing_grade` | Plains |
| A timber trestle where the town road crosses the river | Those three together | Nothing more | Plains |
| Base pads | `pads` | Flat ground | all |
| A dam with its lake and creek, one block of hills | `set_pieces.dam_share` above 0 | `parallel_ridges`, and the block's tile with its wall's line, length, crest and level | Appalachia, on half the worlds |
| A harbour, one block of shore | `set_pieces.harbour_share` above 0 | A sea, `grounds.yard`, and a tile for each shape of coast in `set_pieces.harbour_tiles` | islands, on half the worlds, and desert's coast, on about a third, since fewer of its shores fit one |
| A fort, a walled compound of 256 x 192 m | `set_pieces.fort_share` above 0 | `grounds.yard`, and flat ground for it | all, on about a third of the worlds, islands on a fifth |
| A ruin of the biome's own, on the ground as it grows | `set_pieces.ruin_share` above 0 | `set_pieces.ruin`, one of `SetPieceKit.Ruins` (`mission`, `temple`, `grain_town`, `ironworks`), and flat ground for it | every biome, on half the worlds |

No shipped biome lays everything its land could take. The unit tests solve mixes that do (`MixedBiomes`): the Plains
with valley farms on section lines and a forest, the desert with coal towns, camps, a survey grid and a forest, the
desert with the breaks, their river, a town road and a trestle, and the islands with valley farms and hideouts. Their values are a starting point for a biome that wants the same.

### Giving a biome an existing feature

1. Copy the group from the biome the table names into the profile, and add the pictures it needs to `grounds`. A group
   copied whole is tuned for that biome's land, so expect to retune its slopes, reaches and counts.
2. Name the kits, the lines and the searches, as below.
3. Load the world. `BiomeProfile.Parse` refuses a profile that cannot work and says which key and what is missing.
4. Count over a few seeds how many worlds hold the feature. A world without room for it lays none and reports nothing,
   so a mission that needs one has to allow for that.
5. Look at it from the air, close by and with Rich on and off.

The features are laid in a fixed order, and each keeps off the earlier ones: survey fields, settlements, coal towns,
camps, valley farms, then the roads that join them. The pads and the rail stand before all of them. The forest, trees,
plants and fences are drawn afterwards, outside the deterministic world, and clear whatever stands. Each placer draws
on its own seeded stream, so a feature moves another only by the ground it takes.

### What is refused

A profile is refused at load, with its name and the key, where the profile alone shows that a feature cannot be laid:

- a kit no table of that kind holds, a share not above 0, or a feature that is laid and names no kit;
- a river down breaks the profile never cuts, or beside a rail on the river route;
- a town road or ways through the breaks with no survey grid, or such ways with no grade;
- a kind of line or a ground search that does not exist, or one the profile's worlds can never hold;
- farms that name no line, or one twice;
- coal towns with no rail, no siding or no waste ground, or beside farm yards drawn in the same ground as their waste;
- settlements or section-line belts with no survey grid, and a tree role the counts need that names no model;
- a forest with no tree set or floor picture, a length in it that divides at 0, or cut-overs with no river or rail to
  lie by;
- a survey grid, farms or camps without their pictures, corn or hay without their grounds, and two names for one track
  picture.

A tree model's file that is missing is no refusal: that role draws nothing and the log names it.

### Kits

A feature group names the kits it is built from, each with a share: `"farm_kits": { "timber_farm_row": 1,
"timber_farm_ell": 1 }` lays the two as often as each other. A kit is a layout over the catalogue's models with no
biome in its name (`GeneratedKits`), and each group takes one kind. A group the biome does not lay names none (`{}`).

| Key | Kits |
|---|---|
| `settlements.farm_kits` | `timber_farm_row`, `timber_farm_ell`, `timber_farm_square` |
| `settlements.base_kits` | `tent_camp` |
| `settlements.town_kits` | `grain_town` |
| `settlements.barn_kits` | `fly_through_barn` |
| `farms.kits` | `farmstead`, the stone one |
| `coal_towns.kits` | `coal_town` |
| `camps.camp_kits` | `lumber_camp` |
| `camps.hideout_kits` | `hideout` |

A new kit goes in `GeneratedKits`, and each model it lays states its footprint in `GeneratedModels.Specs` (`Foot`).
Naming a second kit adds a draw, which moves every world of that biome.

### Ground that is taken

Features keep off each other through one record, `Grid.Taken` (`TakenGround`), never by one placer naming another. A
new placer asks it before it takes ground: `g.Taken.Near(p, metres)` with a clearance of its own for the towns,
farmsteads and barns, and `g.Taken.OnPlot(p, metres)` for the plots of camps, farms and lanes where it runs after
those. When its pass is done, the `Grid` constructor enters what it laid: buildings as a place (`Places`), ground that
holds its own clearance as plots (`Kept`), and ways a lane may cross (`Crossed`). A placer keeps its own features apart
itself and enters nothing it gave up.

The survey grid's fields and tracks are in `Survey`, which the valley farms, camps, coal towns and the forest ask,
their clearance being inside the plots. Ask it with `Survey.Holds(p, 0f)` where the points lie closer together than the
9 m a track takes there, and with `Survey.Overlaps(plot)` for a whole box, since a track passes between points 16 m apart.
Pads, pins, set pieces, rivers, the rail and yard quads keep their own records, which a placer asks too. `Grid.Blocks`
holds the boxes of the pins and the set pieces together; `Grid.Pinned` holds the pins alone, which a strike reads as its site.

### The two farm layouts

The survey grid (`fields.seed_share` above 0) and the valley farms (`farms.farms_max` above 0) are two layouts over one
set of inputs, and a profile may lay either or both:

- **Crops.** Both draw a field's kind by the `fields` shares (`wheat_share`, `fallow_share`, `corn_share`,
  `hay_share`, stubble the rest) and its picture and cover from the kind's `grounds` entry. Corn and hay need theirs
  named; `field_ground.py` draws both (`field_corn`, `field_hay`), and no biome owns them. Pasture is each layout's own
  (`fields.pasture_share` per quarter section, `farms.pasture_share` per field).
- **Yards.** `grounds.yard` is the farmyard of both, a harbour's yard and a fort's ground, and `grounds.waste` a coal town's ground beside it. A biome whose
  coal towns take `grounds.yard` names the valley farms' own in `farms.yard_texture`, with its edge under the same stem
  and `_edge`.
- **Tracks.** `fields.track_edge` or `roads.texture` names the one picture of every track, lane and road. It is a
  whole track, 10 m across and 64 m along a repeat, its middle on the line, its paint within 3.5 m of it;
  `plains_ground.py` draws the Plains' and its `track` any other in its own colours (`desert_track`, `island_track`). `fields.track_junction` is a crossing 24 m each way, centred on it.
- **Town road.** `fields.town_road` names the picture of the road between a survey grid's towns, empty for none. It is
  16 m across and 64 m along a repeat, its paint within 7 m of the line. Two more pictures share its stem: `_street`, the
  road with no ditches, its paint within 4.4 m, and `_junction`, a crossing 32 m each way.
- **Fences.** `settlements.fences` and `farms.fences` stand one at each farmstead of that layout.
- **Trees.** `trees.farm_belt_share`, `yard_trees_*` and `dead_*` count for every farmstead of either layout.
- **Fringe.** `farms.fringe` and `fringe_texture` edge a valley field and a camp's dirt. A survey field draws none.

Code asks what either layout laid through `Grid.LaidAt(x, z)`, and which farmsteads stand through `Grid.Farmsteads`,
whose yards each have a frame of their own.

### Survey grid and settlements

Settlements are placed in world space, not as tile objects, on their own seeded stream after the fields
(`GeneratedSettlements`): generated models laid out on the worked ground's lines, each on a yard of whole quads
cleared to bare ground, so no field, plant or stone runs under a building. A survey field lies on open ground within
`fields.max_slope`, so a hilly biome gets few. The islands' slopes leave a grid almost no field at all, and its section
lines then serve the valley farms.

### Valley farms

`GeneratedFarms` lays them after the coal towns. Each farm is a block on a line, cut into strips across it, each turned
a few degrees off the others. Each strip holds pasture, hay and corn fields where the floor is open, flat and out of
the woodlots, kept off the water, the rail, pads, rock and the towns. A farmstead stands at the block's upper end with
a dirt lane down between two strips. Fields are convex plots the ground mesh cuts along their sides, so no field edge
follows a quad, and the forest keeps out of them and draws fencerows along a share of their sides.

`farms.lines` names the kinds of line the farms follow, in order (`GeneratedFarms.Lines`). A biome that lays no farms
names none (`[]`).

| Kind | Needs | What the farms do there |
|---|---|---|
| `valley_floors` | `parallel_ridges` | Lie either side of a valley's floor |
| `rivers` | those, and `lines` on the river route | Lie either side of the water |
| `rails` | a rail share, on the open route or beside a river | Lie past the earthwork. Nothing is farmed along a bridge, a viaduct or a tunnel |
| `section_lines` | the survey grid | Lie beside the section's track, on the quarter sections `fields.pasture_share` leaves open |

- `farms.floor_above` is the height a field may stand over its line's low ground, which beside a rail is the land past
  the earthwork, not the formation.
- `fields.pasture_share` decides how much room section lines have. A grid that fields nearly all its land leaves them
  no ground; 0.5 leaves half of it.
- `farms.reach` is how far the farms spread from a line. A long reach fills a grid of one-mile sections from line to
  line and takes seconds to lay. The tests' mixes use 400 m.
- A new kind of line is one entry in `GeneratedFarms.Lines`.

### Roads

Curved roads are the shared `GeneratedRoads` module, which knows no farm or biome: a caller builds a network of nodes
and links, and the profile's `roads` block (`width`, `turn_radius`, `junction_radius`, `keep`, `sliver`, `texture`) sets
how it plans them. Corners round on arcs, a T junction's mouth flares, and a road is cut into convex pieces the ground
mesh cuts as it cuts a field, its picture running in metres along and across it, so no curve or joint shows a seam. The
farms' lanes and the coal towns' and camps' tracks are its roads. A town or camp road no straight way reaches runs
beside the rail and over it square at a level crossing; no road crosses a river. The survey grid's tracks are its own,
on quad edges. A biome without roads carries the block with every value 0. `keep` is the metres beside a road where no
crop and no wild growth stands, the islands' jungle crowns included.

`GeneratedPortRoad` lays the harbour's road, from an end of the port's back street to the front of the nearer fort or
ruin. In a world with a harbour those two first look for ground such a road reaches, and turn their front to suit it.
The road is up to about 6 km long and follows the land: its search climbs at most 15 m in 100, on dry open ground off
rock, washes, reefs, pads and the rail. The ground along it is then cut or filled by a few metres toward 12 in 100,
fading out 230 m to each side, and no 16 m of the road is left steeper than one in five. A harbour whose way is barred by the
sea, by rock or by such a pitch has no road, and the world is otherwise the same.

A survey track stops short of an open rail's earthwork on both sides, about 200 m from the rail. Where a biome has a
`roads.width`, `GeneratedCrossings` joins the two ends with a road in the track's own picture. The road runs straight
over a rail that lies square across it, turns to cross a slanting one square, and runs beside the rail to the nearest
legal crossing where a siding or a bridge is in the way. A crossing's ground lies within a metre of the formation for
24 m each side, so the road meets the foot of the ballast without a step. The ballast itself is drawn unbroken over
the road, with no planks between the rails. A rail beside a section line is crossed once. A gap stays
open where the rail is not the only thing in the way (rock, the breaks' walls, the grid's edge), where a road would climb steeper
than `fields.track_slope`, and where no legal crossing lies within 400 m along the rail. These roads are in
`Grid.Roads`, a plain list the mesh, the map, the cover, the trees, the fences, the lamps and the telegraph poles all
read, beside the tracks. `width` is the paint's 7 m, so the ribbon shows the whole track.

The breaks stop a survey track at their rim. `GeneratedDescents` opens a share of the section lines that cross them
(`breaks.crossing_share`), the cheapest to grade first and never two next to each other. Such a track follows its line down one
wall, over the floor and up the other at most at `breaks.crossing_grade`. The ground is cut and filled to it, with sides
at one in four, since a steeper one shows as a single facet of the 64 m mesh. No ground within a quad's diagonal of the
river moves, or the bed would rise. So the track fords the river on its bed, and its ruts show on the bars between the
threads of water. A line that would lie more than 200 m in the river is not opened. A track across a descent runs on to
it over the graded side. On the Plains this joins every town of a world to one network.

`GeneratedTownRoads` picks the tracks and crossings that are the town road, where `fields.town_road` names its picture.
It is the cheapest tree that joins the towns, a turn costing as much as 800 m of road and a crossing 1,600 m. It lays no
way of its own, so towns no track joins stay apart. In a town's lot it is a street with no ditches, because the stores
stand 6 m from its middle. Where it meets a track or bends, its gravel junction covers the ditches. What keeps off a
track keeps as far off this road's edge, so a fence stands 8.5 m from its middle and a street lamp by the gravel.

Where the town road crosses the river it runs on a timber trestle (`GeneratedTrestles`), 230 to 330 m long on the Plains.
Its deck lies 4 m over the water in whole 18 m bays and ramps down to the bank at each end, one metre in twelve. The
road's picture ends where the deck meets the ground. Each bay is a model with its own wreck, so bombs open a gap a bay
long. The other tracks ford the river.

Every building in a town has a street at its door. The stores and the elevators stand on the town's two tracks. A side
street runs along each row of houses behind them, to the cross street or round the last store to the main street. The
streets are gravel in a town the town road reaches, and dirt in one it does not.

### Coal towns

They stand at the rail's sidings (`GeneratedCoalTowns`), in world space on their own seeded stream after the
settlements: the mine's tipple over the siding, its works on the side away from the main line, the depot by the track
and rows of company houses along the contour, 40 m clear of the works. A main street runs between the first two rows,
which keep its width clear, and joins the town's road out where one reaches a lane. Coal waste lies under the tipple, the
headframe and the heaps alone. The rises a profile allows (`rise`, `works_rise`) are limits, not needs,
so level ground is enough. A world whose rail is not laid has no town.

Their spoil heaps are world-space cones and ridges the ground's height reads over the 64 m mesh: a heap's quads are cut
into 8 m cells lifted onto it, so the drawn ground, its collider and every height query come to its point or crest. They
are kept off the rail's graded strip and every building's ground, and drawn in `grounds.waste`, or in `grounds.yard`
where the profile names no waste (`appalachia_culm` in appalachia). A biome whose `grounds.yard` is a farmstead's names
`grounds.waste`.

### Lumber camps and hideouts

`GeneratedCamps` lays them before the farms, and they need no farms. Two keys name where each looks for ground, `""`
where none is laid:

- `camps.camp_search` is `cut_overs` (the closed forest's, which lie by a rail or a river) or `open_ground`.
- `camps.hideout_search` is `valley_floors` (needs `parallel_ridges`) or `open_ground`.

`open_ground` works in every biome. It tries points all over the map in a seeded order, as the base pads do, and takes
dry ground off pads, landforms, fields, tracks, the rail and everything standing.

- **On cut-overs** a lumber camp stands below a cut-over on the nearest ground that levels, its yard in packed dirt
  (`camps.dirt_texture`), and a dirt track runs from it to a valley floor or the rail; the fields keep off the track and
  the valley lane crosses it.
- **On open ground** a lumber camp has a track to the rail where one lies within `track_reach`, and faces it. With no
  rail or valley floor that near it has none.
- **On valley floors** a hideout stands at a dead mine near a quiet valley's end, away from the towns, the rail and the
  lumber camps, beside a dirt landing strip.
- **On open ground** a hideout's strip runs along the contour, else across it or at 45 degrees.

The strip's ground is levelled a quad's diagonal past its edges, so the 64 m mesh draws it exactly flat. No farm or
track lies within `hideout_remote` (600 m in appalachia). In a forest a grove stands close round the buildings, clumps
of trees stand over the quiet floor, and the forest clears the strip and its departure runs. The dirt wears into the
meadow at its sides. A strike can name a hideout, which the sites offer as a pirate base with its strip, turned so its
take-off end is the one whose departure the ground rises least over. The strike's reserve starts on that strip
([`career-mode.md`](career-mode.md) "Flight data").

How many worlds find room depends on the land. Raise `strip_cut` and `strip_grade` for hills, and lower `hideout_keep`
and `hideout_remote` for a small or a settled map. On the islands `strip_cut` 25, `strip_grade` 0.03 and `hideout_keep`
900 find a hideout on most worlds, at the cost of deep cuttings.

### Closed forest

A closed forest over a whole world is the profile's `forest` group (`ForestCover`, drawn by `GeneratedForest`),
render-side like the trees.

- **Its trees.** Build the species with a generator that writes a model folder and its `palette.json`
  (`appalachiatree.py` is the worked example), bake each species' stand-in with `impostors.py` and the canopy picture
  with `canopytile.py`, then set `models` to the folder, `floor` to the `generated_ground` picture that darkens the
  ground under the trees, and `seed_share` above 0. The one set there is stands in early autumn.
- **Where it closes.** `open_below`, `slope_lift` and `floor_window` (height over the valley floor), `fray_metres` and
  `fray_depth` (the edge), and the woodlot, fencerow and riparian keys (the open floors).
- **On flat country** no height closes it. Raise `woodlot_share` and `woodlot_metres`, which stand it in patches of
  their own, or set `open_below` far below 0 for a forest everywhere.
- **At rock.** Without a `rock_face` the rock's edge follows its 64 m quads. `rock_wobble` moves the forest's edge off
  them by a noise, and lets a tree stand up to that far onto the drawn rock.
- **What it clears.** The lines, the rail, its sidings and spans, the pads, the pins and the rock have a clearance key
  each. Survey fields and tracks, settlements with a barn's approach, coal towns, camps, farms, washes and the beach
  clear without a key.
- **Beside other plants.** The biome's own plants (`plants`) thin by the forest's cover, and a shelterbelt stands only
  where the cover is under a half. They keep off farms, camps, strips and coal towns with or without a forest.
- **Cut-overs** lie on slopes near a siding or a creek, so flat country gets few and its lumber camps look for
  `open_ground`.

The per-word lists (`hero_metres` to `sheet_metres`, one entry per 3D Scenery word, Off first) set its cost. `hero_fade`
and `mid_fade` give, per word, the share of a tier's reach where its trees start to hand over to the next tier,
`hero_dither` and `mid_dither` the share of that band one tree fades over, `card_saturation` the stand-ins' saturation,
and `thin_widen` how far a thinned stand-in widens to fill the gaps. The forest distance lab (Ctrl+F9) tunes them all in
flight. Off must still read as forest from a plane, since it is the Deck's default. A biome without a forest carries the
group inert, every key 0. A stand-in no tier takes over from (one the thinned tier drops, or a tree of the last tier at
the forest's end band) shrinks away over its band instead of dithering, since a dither with no tree behind it reads as a
stipple. A kept stand-in takes the dither cells its predecessor gives up, so the same tree stays whole across the switch.
Its ground darkening (the litter) builds its material with the forest, behind the load screen.

### Trees on worked ground

Trees a chapter has no card for are generated models placed on the worked ground's lines at render time
(`GeneratedTrees`), outside the deterministic world, so they cannot move a hash. The `trees` group names the model of
each role (`middle_tree`, `outer_tree`, `dead_tree`: a folder, a near and a far model and a width), so a biome plants its
own species. They show with Rich off too, as a chapter's original trees do: the far stand-in at every distance, the near
model inside the 3D Scenery band with Rich on. They are never solid, as no tree card is.

### Rail

A rail line is a second kind of line (`GeneratedRail`, the `rail_*` and `siding*` keys in `lines`), laid on one of two
routes.

- **Beside a river** (`rail_route` `river`) it is laid once the beds are carved, at `rail_clear` metres off its water, `rail_above` over it, through each gap on its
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
- **Across open country** (`rail_route` `open`, `RailRoute`) it needs no river. The Plains and the desert lay one on
  about two worlds in three (`rail_share`, seeded per world); a world without one keeps its ground exactly. The line joins two opposite map edges
  on long tangents and broad curves (`rail_curve`), round pins, large pads and the sea, rides each wash floor on a girder
  bridge and spans deep ground on a stone viaduct where the land forces one, straight and level, its arches springing over dry ground; a span the course curves over is relaid straight, and a course no relay straightens lays no rail. A profile with `rail_bends` (the Plains,
  3) bends a straighter course: two or three seeded waypoints on alternate sides, each moved to cheaper ground within
  500 m, kept only if every curve holds `rail_radius`; the sidings lie on the tangents between. A course that needs more than 1.2 km of
  viaduct and tunnel inside the map, or a viaduct anywhere deeper than the kit's piers reach, lays no rail. A river down the
  breaks is crossed the same way: on a viaduct where the line stands 25 m over the floor, else on a girder trestle that
  runs on until the bank is within 8 m of the rail, so no high fill stands beside the water. Its sites come after it: pads,
  fields, settlements and ground sites keep off its earthwork. Each biome names its own track picture and shoulder tint
  (`rail_texture`, `rail_skirt`): cinder and weeds on the Plains, bleached stone and drifted sand in the desert.

### Rivers and creeks

Rivers run down the valleys of `parallel_ridges`, with creeks, or down the floor of the `breaks` (`river_source`). They are world-space lines (`GeneratedLines`, the profile's `lines` group), planned on their own
seeded stream over the ridge field before the heights solve. A line regrades its valleys and cuts its gaps into the
field, then carves a bed the 64 m mesh can show. Its water is its own ribbon drawn over the ground in the bed and
bank textures, never painted ground quads. Its width swings (`width_swing`, `width_metres`) so wide shallow reaches
alternate with narrow pools. A dam's creek runs from its wall's foot to the next lower water or off the map, and its
lake lies in a bare gravel rim. The water over a line is its own flowing surface (`GeneratedWater`): its
edge past the bed (`water_edge_metres`, `creek_water_edge_metres`), its shelf and gravel bars (`shelf_share`,
`bar_share`) and its speed in pools and rapids (`pool_speed`, `rapid_speed`) are in the same group, a collider the
plane, bullets, AI and altimeter read as the sea.

A river down the breaks is a Bezier curve through control points on alternate sides of their floor, one a bend, two to
`meander_metres`. Each has its own swing (`meander`, `meander_most`) and width (`width_min`, `width_max`, `width_swing`).
It falls as the floor does (`breaks.floor_fall`) and has no gaps, rapids or creeks. With `braid_share` above 0 the water
covers only that share of the bed, in one thread or two that wind between dry bars, so `bed_texture` shows between them.
The Plains' is a wide sand bed about 60 to 120 m across (`river_sand`, written by `plains_ground.py`). A bed picture that
shows must have no direction in it: the bed maps its two halves as mirror images. The desert uses the group for an open rail
alone, and the islands carry it inert.

### The ground at a distance

The ground's far version is per 3D Scenery word (`ground_edges`' `far_metres` and `edge_metres`, Off first, 0 draws
the tile whole). Past `edge_metres` from its middle a tile drops its edge overlays (edge strips, talus, bank mud,
field fringes), and past `far_metres` the core and the map edge's copies draw a far mesh with the ground's kinds,
fields and outlines but no ledges, fine rock cuts or overlays. Appalachia's Off sets 1,500 and 1,700 m, which saves
0.3 to 0.6 ms a pose on the Deck. A tile with a far mesh stays out of the in-flight `WorldMerge`, since it hands over
at its own distance.

### Adding a shared feature

- Build it as a profile group a later biome turns on, every key inert at 0 in the profiles that do not lay it.
- Name nothing in code for a biome: no model, picture or species. The profile names them, in `grounds`, a kit or a key
  of the group.
- Find its ground through a shared source: the survey grid, a line of `GeneratedFarms.Lines`, or the walk over open
  ground (`Grid.SeededSites`, with `Grid.OpenAt` for what a site may stand on).
- Ask `Grid.Taken` before it takes ground, and enter what it laid.
- Draw on a seeded stream or hash layer of its own, so nothing laid by the others moves.
- Refuse in `BiomeProfile.Parse` what the profile alone shows cannot work, and name the profile, the key and what is
  missing.
- Extend a technique that exists rather than copy it for a second biome.
- Test it on a biome that does not ship with it. `MixedBiomes` solves each mix once for every test class, and its
  `AssertApart` checks that no two features share ground.

## Adding a biome, in order

1. **Agree the reference** (below) with the user before any landform work.
2. **Ground pictures and palette first.** Write `<biome>_ground.py` and show its contact sheet. A wrong palette is
   cheap to fix here and costly once every later shot carries it.
3. **Profile and tiles.** Copy the nearest profile, set its chapter, ground kinds, four sky states
   ([A biome's sky](#a-biomes-sky)) and weather kinds ([A biome's weather](#a-biomes-weather)), write `<biome>_tiles.py`, and
   launch `--stage=generated:<biome>,1`. Cost each new shape in tiles before choosing it: a new corner class or seam
   multiplies the guaranteed-solve set, while a world-space field held off pins costs none (the islands' inland
   rise, highlands, cones and pads are fields, and so are the Plains' swell, draws, breaks, butte and mesas over a
   one-class plain, and the ridge-and-valley's parallel ridges over a one-class valley floor). A ragged rim's noise steepens a slope across it: read it at a wavelength well past the shape's
   radius, and check the steepest slope at the 32 m samples, not only at 64 m.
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
4. **Shared features.** Turn on the ones the land calls for, one group at a time
   ([Giving a biome an existing feature](#giving-a-biome-an-existing-feature)).
5. **One landform or feature per step.** Each step measures the world against the reference, ends with a montage beside it at
   the same framing (overviews, Enhanced obliques, Rich on and off), and waits for the user's verdict.
6. **Missions.** Check that the world exposes landmarks and pads, add a port, and fly every career job over it.
7. **Prove the other biomes did not move, and measure both machines.**
   - Compare every other biome's worlds between main and the branch over many seeds, the desert landlocked and coastal:
     each chunk's mesh, the grid, plants, stones and sites. Expect no difference, or explain every one by a change made
     on purpose to that biome. The repo keeps no tool for this. A throwaway test that hashes the solved worlds, run on
     both trees, does it. The trees, the fences and the forest are drawn outside the world, so hash them too.
   - Measure frame time at named poses (a valley, a crest, a meadow, a town, the set pieces, a top-down and a banked
     view, a flown leg) under each sky state. The forest's tour rig (`CSVM_DEBUG_FOREST_TOUR`, `GeneratedForest` in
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

## What a biome offers missions

- Landmarks a mission can name (a volcano, or a grain town's timber elevator), exposed read-only from the solved world.
  Each gets a circuit route a patrol flies: a ring round the volcano's foot, or 500 m round the elevator, joined to the
  nearest lane (`GeneratedSites`).
- Lanes a patrol flies. By default they are the tiles' path pieces, each point `lane_clearance` over the highest ground
  near it. A profile with `valley_clearance` above 0 flies a world with valley lines down its valley floors and through
  its water gaps at that height over the floor, below the crests (`GeneratedSites.ValleyPaths`). A waypoint patrol's
  legs then keep to those lanes. A built viaduct and each tunnel portal are landmarks with a circuit joined to the nearest
  valley lane, and their works a site a strike names. The zeppelins keep the tile lanes and fly level over the ridges.
- A river outside a valley world. Its course is one more lane (`gen_river`), from a square of four tile cells round the
  road trestle or the map's middle, and a landmark, so a patrol flies down it. A road trestle is a landmark with a circuit
  500 m round it, and its three or four bays over the water are a site a strike names (`GeneratedSites.RiverPath`).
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
- Its own sortie models, named in the profile's `sortie` group. `battery` is a generated model with a gun rig that a
  strike's or a ground defence's flak battery stands as, its gun bound by the chapter AA gun's gunner, and its
  presence buys flak over a borrowed chapter that ships no gun. `gun`, beside a battery and null for none, is a
  lighter generated gun that stands in some of the flak places (`Site.FlakModels`, `Site.Heavy`): guns are the common
  defence, and batteries take a growing share as the threat rises, none at one skull. Appalachia's `mg_nest` fires
  a plane's .30 machine gun ([formats/turrets.md](formats/turrets.md#the-machine-gun-nest)). `dump` maps each
  supply dump part (`crate_stack`, `crate`, `tent_wall`, `tent_bell`) to the biome's own model, the layout spacing
  each by that model's footprint. A biome that names none, `"sortie": { "battery": null, "dump": {} }` (`gun` may be
  left out), places the shared tents and crates and the chapter's gun, or no flak where the chapter has none. A new
  sortie model goes in `GeneratedModels.Specs` (a battery with a `Gun` rig matching its file's `turret`, `gun` and
  `firepoint` empties, a dump part with its footprint, `Foot`). Appalachia's are in `data/generated_models/sortie.py`.
- Flat pads for bases in three sizes: small and medium field pads (60 m and 170 m radius) levelled in world space, and
  a large pad that is the 2 x 2 `base-flat` set piece. The profile's `pads` group sets their counts; natural flats
  count too, such as a dormant caldera's floor or a cone's top.
- A pinned set piece (the airfield) stays level: every field is held off pins.
- A job can be about a dam, harbour, fort or ruin the biome lays. `SetPieceWorlds` lists the seeds known to hold each,
  and the two world sweeps (`AppalachiaSweepTests`, `RailedWorldSweepTests`) check the list against the solver. A changed
  share, tile or placer needs a new list.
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
  each from the port's board, and a base defence at the port, is the check of the missions step.

## A biome from a look brief

A briefed biome has no chapter to measure against, so the user's eyes settle every look, and most of the work is
rounds of montage and verdict after each step's first version. Plan for one to six rounds a feature: yard edges, mist and
earthworks take the most, models and mission sites the fewest.

### Lessons

- **Numbers frame the land, the user judges the look.** Real elevation data sets the relief targets and keeps the
  landforms honest (the Plains measure ten times flatter than C2). No measurement settles a look question.
- **Show every montage at the framing the user flies.** Include low obliques at 30 to 150 m, a wide view, and Rich on
  and off. Name each shot's pose so the user can fly to it with `--fly`/`--freecam` and `--pos`.
- **The 64 m quad shows wherever a natural edge follows it.** Gravel yards, the prairie round a settlement and
  partial patches all read as squares unless their outline is a noise field. A box-filtered share of the quads,
  wobbled by two noises at different wavelengths, with an edge overlay fraying it further, removes the squares. Only
  worked edges cut clean (a field's side, a track).
- **Run the land into a clearing, never cut one.** A cleared area round a settlement shows as a square of
  another ground, however its edge is noised. Fields running in up to a noisy margin round the yard remove it.
- **A man-made boundary reads better as a built thing.** A farm's yard edge held square at a field reads right with
  a fence on it, open at the lane. A ragged gravel edge looks wrong there.
- **Regular patterns shimmer.** Painted rows with a fixed period beat against the screen and the mips, worst on
  bare ploughed ground. Lay rows by eye: let them wander, jitter in spacing and break, average them across a period
  in the lower mips, and fade a card layer card by card across a band. A layer faded at one distance shows as a
  stripe.
- **Vary anything repeated, without drawing more.** Farm plans, painted elevator names and dump layouts are picked
  from a hash of position and seed, so the settlement stream draws no more numbers and no other world moves.
- **A placed thing stands on one ground.** A dump or yard whose footprint straddles gravel and prairie, or a
  field's edge, looks misplaced. Nudge it onto one ground after the placer runs.
- **Size a set piece for the largest plane that uses it.** A fly-through barn sized for small planes wrecks a
  larger one.
- **Check what the borrowed chapter brings.** C2's palms come with its vegetation and have to be dropped
  (`plants.drop_models`), and a borrowed mission can bring its own movers.
- **Rule out the rig before calling a regression.** A one-frame suite capture can draw a model as a blob that a
  freecam launch draws correctly, and the Ground Cover option set to `shells` draws no wheat. Read the user's options and confirm in a live launch first.
- **Measure the Deck per change, at named poses.** After a layout change the same pose frames different content, so
  report a delta as what the spot costs now, not as one object's cost.
- **New noise gets its own generator.** A ground recipe's or placer's added draws run on their own seeded streams,
  so the other biomes' pictures and hashes keep their bytes.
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
- **Build every material behind the load screen.** A texture decoded, mipmapped and uploaded when the first
  cell needing it lands costs one 38 to 45 ms frame in flight. Build it with its layer at load.
- **Measure the Deck in Desktop Mode, on screen, in interleaved rounds.** A game launched over SSH in Game Mode
  runs but is not shown. Single runs differ by up to 1 ms at a pose, so compare medians over A-B and B-A rounds.

### The Plains, the worked example

- **Brief.** Thirty-two public-domain FSA photographs and aerial views of the survey grid, and 12 km windows of
  USGS 3DEP elevation over rolling Kansas and the Panhandle breaks. Both are kept in `.scratchKeep\plains-brief\`,
  outside the repo. The swell stands at twice the measured height, and the butte is small.
- **Ground.** Eight pictures with row variants. Young wheat is muted toward the prairie's olive, and the rows are laid
  by eye.
- **Land.** One plain tile class under world-space fields: the swell, dry draws, breaks with a sandy river down them, a
  rare butte and mesas.
  The survey grid snaps to the 64 m quads at the true mile, and its tracks are an edge overlay.
- **Models.** A Blender generator for the farm, town, barn and pirate-camp models, each with a wreck and a far
  stand-in. Their destructible definition is built in code.
- **Settlement.** Settlements are placed on the grid by their own seeded stream. Yards have organic gravel
  outlines, fields running in, farm fences, cattle pens and varied dumps. Shelterbelts and yard trees are render-side
  models.
- **Cover.** Wheat cards on a texture-space lattice that turns with the field's rows, thinned card by card over 40
  to 120 m.
- **Missions.** Elevators, the river and its road trestle are landmarks. Towns, pirate bases and the trestle's bays are
  sites. Amarillo's port trades grain, cattle and helium.
- **Cost.** On the Deck under Off, Enhanced costs 10.6 to 11.5 ms a frame over a town and 11.1 to 13.8 ms by the river and
  its trestle, where the river, the roads and the trestle add 0.9 to 2.8 ms. The Original look costs 2.3 to 3.4 ms there.

### The ridge-and-valley, the second worked example

- **Brief.** Forty-four public-domain or CC0 pictures and thirteen 12 km windows of USGS 3DEP elevation over the
  Pennsylvania and Virginia ridges, kept in `.scratchKeep\appalachia-brief\`, outside the repo. No chapter lends a
  seen model: trees, buildings, the flak battery, the sortie's dump and the effects are generated.
- **Land and lines.** Parallel ridges over a one-class valley floor, a river and creeks as world-space lines with
  their own water, and a rail beside the river with a viaduct at a gap and a tunnel on about half the worlds.
- **Forest and sky.** A closed early-autumn forest in tiers over a canopy surface, and four sky states, a hazy
  afternoon, a dawn with valley mist, a dusk and a moonlit night, each its own weather file and lighting entry. Only
  Appalachia's dawn is misty.
- **Settlement and missions.** Coal towns at the rail's sidings, valley farms on curved roads, lumber camps and
  hideouts with a landing strip; valley lanes, set-piece circuits and per-sortie loops; Bluefield's port.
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
