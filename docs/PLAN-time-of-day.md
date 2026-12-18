# Time of day on generated worlds

**ACTIVE PLAN** (written 2026-12-17). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers #493: a generated world flies at dawn, day, dusk or night, and the career rolls,
names and pays for it. The sky list is built so that seeded weather can join it later without moving
anything this plan ships. #493 was read against the code while this plan was written: no generated
biome has a night sky, and three of the four have no sky of their own. Its statement that contracts
already carry a time of day is wrong, see below.

Out of scope, each with a follow-up issue: seeded weather (#639) and runway and camp lights (#640).

## Milestone goal

- Each generated biome has four skies of its own, one per time of day.
- A career contract over a generated world rolls its time, the board names it, and a rolled night pays more.
- Towns show lit windows and real street lights at dusk and night, and race gates stay readable.
- At night in a career sortie, AI pilots, turrets and flak notice targets at a shorter range.

**No weather is rolled here.** Each time has one sky with its own built-in weather. Storm, overcast and
rain skies belong to the follow-up, which adds entries to the list this plan builds.

## Decisions (2026-12-17)

| # | Question | Decision |
|---|---|---|
| 1 | Which times | **Dawn, day, dusk and night**, as fixed skies. No moving clock |
| 2 | The borrowed day of the desert, islands and Plains | **Each gets its own day sky**, as PLAN-appalachia-biome decision 46 says. Their daytime look changes |
| 3 | Time against weather | **One sky per time for now.** Its built-in weather is only that time's default and must stay changeable: seeded weather comes later |
| 4 | How weather joins later | Each sky carries a **name and a time**. A time may list several skies, the first its default. The career rolls the time first and the sky within it on a separate draw, so adding a sky never changes a contract's time |
| 5 | Appalachia's present skies | `mist` is its dawn, `afternoon` its day |
| 6 | Mist elsewhere | **Only Appalachia has a misty dawn.** The user: it makes no sense in a dry area. The other three dawns are clear |
| 7 | Odds | Day 40 %, and dawn, dusk and night 20 % each, as career tunes |
| 8 | Board and pay | The board names dawn, dusk or night. A rolled night pays 15 % more and adds one skull. The weather line borrowed from the chapter goes on generated worlds |
| 9 | La Push (C1B) and Manhattan (C5) | Always night, and their fees and threat stay as they are |
| 10 | Night level | **Bright moonlit**: full moon, stars, blue-grey ground, ridges and planes readable at a few kilometres. Brighter than C1B |
| 11 | Ground lights | Lit windows, and street lights in towns |
| 12 | Street lights | The user: they "could be **real lights**". Nearby lamps light the ground, and every lamp shows a glow |
| 13 | Scenarios | The author picks the time in the scenario editor on a generated map. A file without one flies by day |
| 14 | Air races | Roll any time, night included, with no bonus |
| 15 | Night gates | **A floodlit look**: the gate shader keeps the gates near their day brightness at dusk and night |
| 16 | AI at night | **Everyone sees less**: pilots, turrets and flak on both sides at 60 % of their range, at night only |
| 17 | Where decision 16 applies | Every career night sortie, C1B and C5 included. The campaign, Instant Action and multiplayer keep the original's ranges |
| 18 | Order | Appalachia's dusk and night first, for the user's look verdict, then the other three biomes, then the rules |
| 19 | Sun glare at dusk and dawn | A third of the full glare over generated worlds. A biome's day and every chapter keep it full |
| 20 | Lamp colour | A pale electric yellow, the incandescent lamp of 1937. Farmhouse windows may stay orange |
| 21 | The moon's size | As wide as the original's moon card, 7.5 degrees. The sun's disc stays as it is |
| 22 | The pilots' range at night | Stays at 60 % for now, knowing that career pilots notice at 10000 m by day, so 6000 m at night |
| 23 | A scenario's night | Named on the board, with no night share and no skull: only a rolled night pays (the orchestrator's call, open to the user) |
| 24 | Race gates on C1B and C5 | Keep their look: the floodlit floor applies over generated worlds only (the orchestrator's call, open to the user) |
| 25 | The dome's painted clouds | Removed, they read too blurry: a biome's sky is clear where the volumetric clouds do not draw |

Assumptions put to the user and not objected to: the skies, windows, lamps and gates draw in both
graphics modes; unique contracts built on original presets stay as they are; `--stage` without `--sky`
flies by day.

## ⚠ Read this before implementing anything

| # | The wrong claim | How it died |
|---|---|---|
| 1 | Career contracts already carry a time of day (#493's text) | `ContractModifiers.Roll` copies a fixed flag per chapter from `career_weather.json`, true for C1B and C5 alone. Nothing is rolled |
| 2 | The weather line on a generated port's board is what the sortie flies | At Bluefield the sortie flies the biome's own state (`SkyStage.BuildWeather`), while the board and the fee use C2's rolled weather |
| 3 | Smuggling runs have watchers that see by distance | `Site.StepCeiling` raises an alert from height over the ground alone. Decision 16 does not touch it |
| 4 | A career pilot attacks inside 2000 m (C14) | `InstantActionRuntime.ApplyActorVolumes` sets every career enemy's, rebel's, third party's and wingman's volumes to 10000 m over the airframe's 2000 m, so a career night gives them 6000 m. The 2000 m holds for an allied third party, a camera escort and a scenario flight's default engage |
| 5 | A recon's enemies notice the player by attack range (C14) | A recon net wakes on `CareerTunes.ReconNetWake` from its centre (`Opposition.StepNets`), independent of sight |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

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

### Wave A, the structure and Appalachia

1. ☑ A sky carries a name and a time
2. ☑ Moon, stars and night clouds on our own sky
3. ☑ Appalachia's dusk and night
4. ☑ Lit windows at dusk and night
5. ☑ Street lights in towns
6. ☐ Steam Deck cost and the user's look verdict
16. ☑ Every coal town has a main street (#601), before A6's verdict

### Wave B, the other three biomes

7. ☑ The desert's four skies
8. ☑ The islands' four skies
9. ☑ The Plains' four skies, with windows and street lights
10. ☐ The second look verdict

### Wave C, the career

11. ☑ The time roll, the board line and the night pay
12. ☑ Air races at any time, with floodlit gates
13. ☑ A time choice in the scenario editor
14. ☑ Shorter AI, turret and flak ranges on a career night
15. ☐ Documentation and closing #493

## Dependency and parallelism notes

A1 blocks everything: every later item reads the time it adds. A2 comes before A3, and A3 before A4
and A5, which need a night to be judged in. A6 is a stop for the user's verdict, and no Wave B sky is
authored before it. B7, B8 and B9 touch separate biome files and can run in parallel; B10 follows all
three. C11 comes before C12 and C13, which carry the time to a launch the same way. C14 needs only A1
and C11. A4 and A5 may both edit the generated models' build, so do not run them in parallel.

---

# Wave A, the structure and Appalachia

## A1 ☑ A sky carries a name and a time

**Landed.** Each entry of a profile's `sky.states` is `{ "name": ..., "time": ... }`, the time a
`BiomeProfile.SkyTime` (dawn, day, dusk, night) read through a string-enum converter on the profile's JSON
options that refuses integers and unknown names; the profile has no other enum, so no other key changes.
`Parse` refuses an empty or repeated name and a non-empty list with no day sky. `SkyTune.Default(time)` is
a time's first listed state. `WorldSpec.SkyState` is the flown state, with `Sky` its name and `SkyTime` its
time; with neither `--sky` nor a career roll it is the default day, not the first entry. `SkyTune.Roll`
stays an even roll over every state until C11.

Night comes from the time: `WeatherState.ZoneWeather` has a nullable `Night` mark, null for every chapter
(the fog-colour and moonlit rule stands), and `WeatherRig.LoadWeather` sets it on every zone of a biome's
own sky (`WeatherState.SetNight`, true for a night-timed state only). `IsNightSky` reads the mark first, so
a dark day storm stays day. The lighting lab's Night switch is disabled over a biome's own sky
(`WeatherRig.TimedSky`).

The roll TODO: a roll that lands on a time the biome lacks has no sky to fly. C11 lands after Wave B, so
Wave B adds a profile check that every biome listing any state lists all four times, and the roll needs no
fallback.

⚠ For the seeded weather follow-up (#639): the shader twin `csky_night_fog` in
`shaders/csky_atmosphere.gdshaderinc` still decides night from the fog colour alone. It darkens the fvol
cards (`Effects/FogVolumeClutter.cs`), the C5 city models (`Mech3/CityModels.cs`) and the chapter clutter's
night fog (`SceneBuilder`'s `clutterDark` arm) under Enhanced. A dark day storm over a biome would turn
those on while the rig calls it day, so #639 must feed the time mark to the shader (a global parameter)
before it adds a dark day sky.

**Verified.** `RunTests.ps1 -Quick` on the branch: 2171 units and 14 engine suites passed. The agent's run of
the moonlit, career weather, career rescue, vegetation, graphics switch and island suites passed. No golden
flies a generated world, so no picture check covers this. Both Appalachia skies are day under the old rule
and the new one.

**Original approach (kept for reference).**

**Goal.** A biome profile lists its skies with a time each, and the session can ask which time it flies.

**Evidence (confidence: traced).** `BiomeProfile.SkyTune.States` is a list of names, read by
`WorldSpec.Sky`, which takes `--sky`, else `SkyTune.Roll` on a career seed, else the first. Night is
decided elsewhere, by `WeatherRig.IsNightZone`: a `FOG_COLOR` luminance under 0.25
(`NightFogLuminance`), or the lighting table's moonlit flag under Enhanced.

**Approach.** Give each entry of `sky.states` a `name` and a `time` (dawn, day, dusk, night). A time may
repeat, and its first entry is its default. `WorldSpec` exposes the sky's time beside its name. A launch
with neither `--sky` nor a rolled time flies the default day. Everything this plan adds reads the time.
Until Wave B a biome may have an empty list, or a list missing some times. A roll on a missing time is
left to a Wave B profile check that all four times are present, as **Landed** says.

**Model recommendation.** High: every later item rests on this shape.

**Verify.** Unit tests: the profile parses, a repeated time gives its first entry as the default, an
unknown time is refused, and a third sky added to a time leaves the others' defaults alone.
`--sky=mist` and a plain `--stage=generated:appalachia,1` draw the same frames as before.

**⚠ Traps.** The dark-fog night rule is right for a moonlit sky but would read a dark day storm as
night. Do not let windows, lamps, gates, pay or AI read `IsNightZone`. Decide here whether a biome's own
sky also sets the rig's night from its time, since the follow-up needs it.

## A2 ☑ Moon, stars and night clouds on our own sky

**Landed.** `BiomeSky.Dome` reads the zone's night mark. A night dome draws a mottled moon disc 7.5 degrees across, the width of the original's moon card (decision 21),
in a small halo at `SunDirection`, no sun glow, and stars: at most one to a cell of a cube's faces, kept off the cell
edges, each drawn at least a pixel wide (`fwidth` of the view direction) with its light kept. The dome paints no clouds (decision 25). The dome marks
the moon with `MoonCardMeta` and has no `sun` child, so Enhanced aims the light at the moon and Original lights from the
same authored bearing. `SkyStage.BuildFlare` builds no flare over a night biome sky, so neither rig logs a gate
disagreement.

`WeatherRig.IsNightZone` reads the night mark before `NightOff`: a biome's own sky is night or day by its time alone,
with the volumetric clouds on or off, so night keeps its energy caps, its authored fog range and the moon bearing under
them. A chapter's mark is null, so `NightOff` acts on C1B and C5 as before. The volumetric clouds keep their daylight
presets; the state's lighting tune darkens them in its `clouds` layer (`cloud_r`, `cloud_g`, `cloud_b`, and `god_rays`
0, since the shafts greyed the whole night sky).

The forest, canopy and clumps multiply `csky_vegetation_light`, whose gain of 3.6 clamps a moonlit forest near its day
level and a dusk forest to white, brighter than the ground beside it and without the light's cast. The tune gains a
`vegetation_light` field, a multiplier on that gain before the clamp, 1 by default, so no chapter changes.

**Verified.** `RunTests.ps1 -Quick` on the branch: 2171 units and 14 engine suites passed. The agent's runs: all
10883 unit tests that can run, the flare, moonlit, cloud, graphics switch and generated world suites, and all 30 golden
shots unmoved, the night chapters' among them. The captures were reviewed in all three modes.

**Original approach (kept for reference).**

**Goal.** A night sky shows a moon disc, stars and clouds lit by the moon, and the light falls from the moon.

**Evidence (confidence: traced).** `BiomeSky.DomeShader` draws a haze-to-zenith gradient, a sun glow and
disc, and painted clouds. It has no stars and no moon. `BiomeSky.Dome` marks the sun's place with
`WorldBuilder.SunCardMeta`, and `WeatherRig.SkyAnchorOrientation` aims the light at that card, or at
`MoonCardMeta` under a night zone. Original ignores the dome and lights from the zone's authored
orientation. Both flare rigs look for a dome child named `sun`; without one no flare draws, but
`LensFlareRig` warns that its gates disagree, since C2 and C3 register flare textures. The volumetric
clouds set `WeatherRig.NightOff`, which lifts the night energy caps and the authored fog range, and their
cloud colours are fixed day presets.

**Approach.** Draw the stars and the moon in the dome shader at night only. Stars are placed by
direction, so they do not slide with the eye. Mark the moon with `MoonCardMeta` and leave the sun card
out, so the light, the shadows and the flare follow the existing night path. Stand the moon at
`BiomeSky.SunDirection` of the zone, so both graphics modes light from one place. Suppress the sun disc and
glow at night, and silence the flare warning for a biome's own dome. Give the volumetric clouds a night
colour, and keep the night level the same with the clouds on and off.

**Model recommendation.** High: shader work with a look to judge.

**Verify.** Night captures in Original and in Enhanced with the volumetric clouds on and off: the shadows point away from the moon. A day capture
is unchanged. Look for star shimmer while turning.

**⚠ Traps.** The lens flare anchors to the dome's sun node (`SkyStage.BuildFlare`). The dome's painted
clouds are coloured for day and need a night colour.

## A3 ☑ Appalachia's dusk and night

**Landed.** `appalachia_profile.json` lists `dusk` (dusk) and `night` (night) after `afternoon` and `mist`.
`appalachia_dusk_weather.zrd.json`: the sun 6 degrees up at bearing 285, warm (255, 176, 120), a pink-buff haze
(214, 172, 146) under a blue-violet zenith, fog 500 to 8000 m. `appalachia_night_weather.zrd.json`: the moon 35
degrees up at bearing 200, a grey-blue haze (44, 54, 78) under a near-black zenith, fog 1200 to 9000 m kept as authored
in Enhanced, `SUNLIGHT_DIFFUSE` 0.6 and `SUNLIGHT_AMBIENT` 0.22 in pale blue (Original's world light 0.5 against C1B's
0.43), no valley mist. Dusk's
`SUNLIGHT_DIFFUSE` 0.8 and `SUNLIGHT_AMBIENT` 0.35 put Original's world light at 0.72 against the day's 1, so the town's
lights show; its tune raises the Enhanced energies by the same factors. The lighting tune's `NIGHT` block lifts the capped moon to sun 1.2 and ambient 2.2, puts the day
block's green sun tint back to white, lowers the saturation to 0.6, the vegetation to 0.35 and the clouds to a third;
`DUSK` puts the green tint back and sets the vegetation to 0.35 and warm clouds. Unit tests pin the four states, the night
key on each state's fog colour, an even roll over four, and the night mark under `NightOff`.

The TODO on the fog key: night's fog is 0.21 by the rig's key and about 0.037 linear by `csky_night_fog`'s, dusk's 0.69.

Found while looking: at dusk the borrowed C2 flare's sun wash (`LensFlareRig`, up to 66 % white whenever the sun is on
screen, through ridges too) whitens every view toward the low sun. It is the decoded behaviour. The user
chose a third of it over generated worlds at dusk and dawn (`SkyStage.GlareOf`, read by both flare rigs); a biome's day
and every chapter keep the full glare. A plane at 3 km reads as a dark silhouette on the night haze,
fainter in Enhanced than in Original.

Captures: `.scratch/A3/<clouds|noclouds|original>/<dawn|day|dusk|night>/`, one montage per mode
(`.scratch/A3/montage_<mode>.png`).

**Verified.** `RunTests.ps1 -Quick` on the branch: 2171 units and 14 engine suites passed. The agent's runs: all
10883 unit tests that can run, the flare, moonlit, cloud, graphics switch and generated world suites, and all 30 golden
shots unmoved, the night chapters' among them. The captures were reviewed in all three modes.

**Original approach (kept for reference).**

**Goal.** Appalachia flies at all four times.

**Evidence (confidence: direction-sound, the values TUNE).** The recipe is `docs/generated-biomes.md`,
"A biome's sky": a weather file per state and the state's block in `appalachia_lighting.json`. The night
path caps the sun and ambient energies and keeps the authored fog range, where a day zone's is doubled.

**Approach.** Write `appalachia_dusk_weather.zrd.json` and `appalachia_night_weather.zrd.json`. Night
follows decision 10. Author its fog range at the distance wanted, since Enhanced does not double it.
Tune in the lighting lab, and check on disk that the lab saved.

**Model recommendation.** High: look authoring.

**Verify.** A montage of all four times over a town, a ridge line, the river and the forest, in both
graphics modes, for A6. A plane and a ridge at 3 km read clearly at night.

**⚠ Traps.** Night's fog colour must stay under the 0.25 luminance key and dusk's over it. Forest,
canopy and water have their own light terms, so look at each at night (#372 was vegetation too bright
at night).

## A4 ☑ Lit windows at dusk and night

**Landed.** The window kits' glass is exported as `models/<model>.panes.json` (16 files: the Plains town's
house, three stores and two town houses; the farmhouses, bunkhouse and cookhouse; the coal towns' three
house paints, store, church and depot). `model_kit.write_panes` cuts each pane from the glass faces' UV
cells, lifted 6 mm off the wall, and `MakeVegetationModel.ps1 -Panes` writes only these files, so no model,
texture or photo changed. `GameSession` passes `lit` to `GeneratedWorld.Apply` when the sky's time is
dusk or night, and `GeneratedModels.Builder` then adds, for a house that burns (`WindowLight`, seeded by
`CityModels.Seed` of its position, 60 % of houses and of their windows, four window sets), a self-lit
shadowless `pm_lit` pane mesh shared per model, set and light, under `pm_healthy`. A derelict file has no
panes, a death hides them with the healthy group, and a day build adds no node. The colours are C5's yellow
and orange window lights (`CityModels.WindowLights`); C5's pale and blue ones read white on a house at night.

Past 500 m a pane falls under a pixel, which the plan's "draw on near and far alike" missed. A second node,
`pm_lit_far`, holds one glow point per lit window (the city lights' sprites), shown from `LodMetres` and
fading out by 5 km. The panes stop at 500 m, so a lit house draws one of the two.

**Verified.** The agent's `RunTests.ps1 -Quick` (2173 units, 14 engine suites) and the `generated-models` suite
passed; the suite checks that a day build has no pane, a night build lights houses, and a death darkens them.
Captures at 200 m, 1 km and 3 km read warm in both graphics modes. Not seen yet: dusk, the real night sky, and
a flight across the 500 m handover. A6 measures whether dropping the panes past 500 m is worth it.

**Original approach (kept for reference).**

**Goal.** A share of the houses in farms, towns and coal towns show lit windows at dusk and night.

**Evidence (confidence: traced).** Each placement is its own node with shared meshes (`GeneratedModels`).
The Plains town kit (`farm_town.py`) keeps its glass as surfaces of their own, `window` and `shopwindow`.
The farms and coal towns bake every face into one atlas material, so their glass cannot be told apart at
runtime, and only `TEXCOORD_0` is read. Near meshes hand over to far ones at 500 m, and no far mesh in any
kit has windows. Nearly every window of the baked kits comes from one function, `window()` in
`model_kit.py`, which lays the glass quad. C5 lights its windows from a seed hashed from the building's
position (`CityModels.Seed`).

**Approach.** Do not rebake the atlases. Export each kit's panes as a separate small mesh of quads, from the
geometry the generators already build, and draw it just proud of the glass on near and far models alike, at
dusk and night only. One mechanism serves every kit. The share of lit houses and their colour come from the
building's position, as C5's do. Derelict farms stay dark, and a destroyed house loses its lights.

**Model recommendation.** High.

**Verify.** Captures at 200 m, 1 km and 3 km at night, the far model stage included. By day, no frame moves.

**⚠ Traps.** A town must not go dark at the 500 m handover. Tunnel and dam windows are not houses. The
night exposure pushes a lit window toward white (the note in `CityModels`).

## A5 ☑ Street lights in towns

**Landed.** Two models in `setpieces.py`: `street_lamp`, the cast-iron `lamp_post()` at 4.6 m, for a Plains
town, and `pole_lamp`, a 7 m timber pole with a steel arm, an enamelled shade and a bare bulb, for a coal
town. Each is a destructible with 5 hit points and solid hulls, as the pump trough and crates are, and topples
whole (`Mast`). `GeneratedSettlements.Lamps` derives the places from the town records by geometry alone, with
no draw: six `street_lamp`s 30 m apart on alternate sides of a Plains town's main street, 5 m off its middle,
and in a coal town a `pole_lamp` 3 m before the company store and the church and one between every fourth
pair of houses in a row (`GeneratedCoalTowns.Lamps`). A lamp keeps off models, water, pads, paving, tracks,
the rail's middle by 8 m, lanes and a camp strip's approach. `GeneratedWorld.Apply` builds the lamps after
every other object and never adds them to `Grid.Objects`, so no seeded draw, model index, career site or
map entry moves. The posts stand by day too. The ground within 24 m of a lamp is cut to an 8 m grid with a corner
under the lamp (`GeneratedWorld.LampCell`, `LampCutReach`), before the outline and the lot's field are told apart:
Original graphics reads a point light at the ground's corners alone, and on the Plains' wide pieces no lamp lit a pool.

At dusk and night (`Builder.Lit`, renamed from `LitWindows`) each lamp gets `pm_lamp` under `pm_healthy`: a
self-lit prism over its lantern or bulb and a glow point at its middle. The plan's glow sprite alone does not
show near: a point sprite draws a few pixels here and the lantern hides it, so the lit glass carries the near
look and the glow point the distance. `GeneratedModels.SubmitLamps`, a `WorldLights` source registered beside
the fires, adds `WorldLights.AddLamp` for each lamp still standing. A lamp ranks at 0.05, under a fire's
0.25, submits in both graphics modes, reaches 6 to 22 m from its glass, and fades out smoothly between 350
and 650 m from the nearest viewer. A dead lamp hides `pm_lamp` with the healthy group and submits nothing. A
works site does not adopt a lamp near it (`Site.InCamp`). The town records carry no derelict or attacked
state, so every town's lamps light.

**Verified.** The agent's runs passed: `-Quick` (2174 units, 14 engine suites), the generated model and world light
suites, five career suites that fly Plains and Appalachia, and 13 unmoved goldens. A hash of every placed object on
three seeds each of Plains and Appalachia is the same with and without the lamps. The captures were reviewed in both
graphics modes. A fight over a lit town is not shown, but the rank that decides it is tested.

**Original approach (kept for reference).**

**Goal.** Town streets have lamps that light the ground near the player and glow from further away.

**Evidence (confidence: traced).** `WorldLights` pools the nearest point lights, and other runtimes add
theirs through `AddSource`, with a rank. Under Enhanced they become real `OmniLight3D`s, budgeted at 64, 48
or 32 by effects level. They light generated ground, houses, track, water and crops per pixel, and never
trees, bushes or clutter sprites, which are unshaded. Original reads up to 16 per vertex, and generated
ground has a vertex every 64 m, so a lamp hardly shows on it there. A light fades out between 900 m and
1500 m. Neither town type lays a street: a Plains town has a main axis with stores 15 m either side of it
(`GeneratedSettlements`), and a coal town has house rows and a store line by the track
(`GeneratedCoalTowns`). `setpieces.py` has a `lamp_post()`, used on the dam alone.

**Approach.** Make a lamp post model from `lamp_post()`. Derive its places from the two town records: along
the Plains main axis, and along the coal town's rows and store line. Submit the lamps near a viewer from one
source, registered where `GameSession` registers the fires, at a rank well under a fire's 0.25. Give every
lamp a glow sprite, so a town reads beyond the lights' reach and in Original.

**Model recommendation.** High: it shares a light budget with combat.

**Verify.** A night pass over a town at low level: the ground under the lamps is lit, and no lamp pops
in or out. Start a fight over the town and check that explosion and fire lights still show.

**⚠ Traps.** The pool ranks by significance, so a street of lamps can take a burst's slot. Fires carry a
lower rank weight for that reason (`FireRankWeight`), and lamps need one too. `MaxActive` is a per-vertex
cost in the shaders; do not raise it.

## A16 ☑ Every coal town has a main street

**Landed.** `GeneratedCoalTowns.LayTown` lays the town's main street with its houses. The second row's houses step up
the slope until the road's width, `GeneratedCamps.StreetKeep` and a metre of slack stay clear above the first row's
backs. The street's middle (`Town.Street`, stations every half a house pitch) runs that far over each back and falls
off it gently between houses, so it bends smoothly along the rows. The rows begin `WorksKeep` (40 m, a tune) inward
of the mine's innermost building, so no house stands among the works. A row may run up to `RowReach` (240 m) past the
siding's far end, so the count holds. No draw was added and none reordered.

`GeneratedCamps.Link` runs the main street out from either end, straight on past its last station as far as the road
keeps off every building. Else it tries a street before the first row. Else it lays the edge road and joins the main
street to it over the top of the town (`Around`). Where no road reaches a lane, the street is laid alone. The lamps
(`GeneratedCoalTowns.Lamps`) stand along the street's upper edge every two house pitches, between the houses, wherever
the street was laid. The second row then drops its own row lamps. The store, church and other rows keep theirs.

The coal waste lies only under the tipple and the headframe now, not under the powerhouse or vent house. Its noisy
outline draws in `WasteShrink` (8 m) from a farmyard's (`Grid.YardField`). Its colour is unchanged: the heaps draw
the same `appalachia_culm`, so a lighter cinder under the works needs a ground key of its own.

**Verified.** The agent's runs: `-Quick` (2176 units, 14 engine suites), the camp and coal town classes in every tier,
the 20-seed street sweep, and five generated world and career suites passed. The before and after captures were reviewed
from above and at street level.

**Original approach (kept for reference).**

**Goal.** Every generated coal town has a main street between its houses, joined to the road that leaves the town,
with the street lamps along it.

**Evidence (confidence: traced).** Issue #601. `GeneratedCamps.Streets` runs the town's road in between two house rows
where they leave 7 m and 2 m either side. `GeneratedCoalTowns.LayTown` steps each house up to 12 m along the slope
with nothing holding the next row clear, so two of the four towns on seeds 1 and 12 get no street. The lamps
(`GeneratedCoalTowns.Lamps`) stand by the house rows and know no street.

**Approach.** `LayTown` picks each house's step so that a street's width stays clear for at least one pair of rows, out
to the end a road can reach. The lamps then follow the street, and the rows without one keep theirs.

**Model recommendation.** High.

**Verify.** Every coal town on at least 20 seeds has a street, or the report says why not. Captures before and after.

**⚠ Traps.** Moving a house moves the object lists of every Appalachia seed. A street may cost a row houses on a steep
slope, and a town needs four at least. Which end a road reaches is decided later, in `GeneratedCamps.Link`.

**Additions from the user.** Keep a visible gap, about 40 m to start (a tune, judged by looking), between the house
rows and the works' buildings and heap; the store, church and depot belong to the town. The house count holds, and a
town never falls under four. Reduce the black coal ground to the works and the heap's foot, and lighten it toward a
grey-brown cinder if it still reads too strong by day, the heap staying dark. Captures before and after show both,
with one pose from above holding the works, the houses and the waste ground, by day and at night.

## A6 ☐ Steam Deck cost and the user's look verdict

**Goal.** The user has accepted Appalachia's dusk, night, windows and street lights, at a known cost.

**Evidence (confidence: direction-sound).** Steam Deck OLED, Linux export, 1280x800, the Deck's default settings,
median frame time of two runs in ms (day, dusk, night). A low glide over the coal town: Enhanced 19.03, 20.12, 18.73;
Original 5.45, 5.93, 6.04. A glide over the forest: Enhanced 17.88, 18.44, 16.52; Original 6.32, 6.30, 6.46. Every case
is inside 10 % of day but Original's town at night, 10.8 % or 0.6 ms over. The panes stop drawing past 500 m since that
measurement, and the towns change under A16, so the town legs are measured once more before landing.

**Approach.** Measure the same flown legs by day and by night on the Steam Deck. Build the montage, then
ask for the verdict on each look separately.

**Model recommendation.** Medium.

**Verify.** Dusk and night within 10 % of the day's median frame time on the same leg.

**⚠ Traps.** The verdict is the user's, never a metric's. Copy captures out before removing the worktree.

# Wave B, the other three biomes

## B7 ☑ The desert's four skies

**Landed.** `desert_profile.json` lists `haze` (day, listed first, so a plain `--stage` flies it), `dawn`, `dusk` and
`night`, each with its `desert_<state>_weather.zrd.json`. Haze: the sun 30 degrees up at bearing 166 (the borrowed C2
dome's sun stood at 26 and 166, so the shadows fall as before), warm white (255, 244, 226), a dusty cream haze
(220, 212, 196) under a pale blue zenith (80, 132, 204), fog 1500 to 9000 m. Dawn: the sun 8 degrees up at bearing 95,
rose (255, 200, 170), a rose-lilac haze (214, 190, 196) under a cool blue zenith, fog 1600 to 9000 m, no `VALLEY_MIST`.
Dusk: the sun 5 degrees up at bearing 260, orange (255, 150, 90), an orange haze (226, 150, 110) under a violet zenith
(60, 52, 112), fog 1000 to 8000 m, diffuse 0.8 and ambient 0.35 (Original's world light 0.72). Night: the moon 38
degrees up at bearing 200, blue light (140, 164, 224) and ambient (120, 140, 210), a grey-blue haze (46, 56, 82) under a
near-black zenith, fog 1500 to 10000 m kept as authored in Enhanced, diffuse 0.6 and ambient 0.22 (world light 0.5). The
fog keys: night 0.22, dusk 0.64, both on the right side of 0.25. Every state's cloud layer is 2400 to 3200 m.

`desert_lighting.json`: the day block's sun tints (1.5, 1.5, 0.9, and the GI's 1.39 and 0.6) answered C2's blue sun
(0.5, 0.6, 1.0) and would turn the new warm sun yellow, so they are gone. `DAWN`, `DUSK` and `NIGHT` blocks follow
Appalachia's: dusk raises the energies and sets the vegetation to 0.35 and warm clouds, dawn lifts the ambient and sets
the vegetation to 0.6, night is Appalachia's night block without the green tint to undo. The desert has no towns,
windows or lamps, and no dust layer of its own, so nothing on the ground lights or needs darkening at night; the moon
alone shows the mesas, buttes, the scarp and the rail. `BiomeProfileTests` pins the desert's four states, checks its
weather files as Appalachia's (no valley mist on any), rolls it on a career seed, and checks that a biome listing any sky
lists all four times (A1's TODO).

Look notes. The day keeps the borrowed day's ground and shadows; the sky turns from C2's lavender to blue with a
cream dust band, and the hard fog wall at 4.8 km in Enhanced and 2.4 km in Original goes, so a plateau 4 km away now
shows. Enhanced still hazes the far plateau at 4 to 5 km more than the linear fog alone suggests. Dusk is strongly
orange in both modes and the haze takes the far ground to orange; Original's dusk overview is the most washed frame.
Night reads blue-grey under Enhanced with the clouds on and off alike, and a mesa at 3 km stands out against the haze;
under Original the yellow sand keeps the moonlit ground warmer, as in Appalachia's Original night. The volumetric clouds
under dawn are grey-bottomed. The weakest: dawn, whose ground is near the day's brown and whose rose shows mostly in the
sky.

Captures: `.scratch/B7/cap/<enhanced|original|noclouds>/<borrowed|dawn|haze|dusk|night>/`, seed 7 under `cap7/`,
montages `.scratch/B7/B7_montage_<mode>.jpg`, `B7_night_noclouds.jpg`, `B7_seed7.jpg`.

**Verified.** The agent's runs: the biome, sky, weather and career unit classes (1355 tests), ten flare, moonlit, cloud
and generated world suites, 13 goldens unmoved, and `-Quick` (2176 units, 14 engine suites). The montages of both
graphics modes were reviewed.

**Original approach (kept for reference).**

**Goal.** Barstow's desert flies its own dawn, day, dusk and night.

**Evidence (confidence: direction-sound, the values TUNE).** `desert_profile.json` has an empty sky list
and borrows C2's weather and dome. `desert_lighting.json` is already its own.

**Approach.** Four weather files and lighting blocks, on the level accepted in A6. Dawn is dry and clear,
with no `VALLEY_MIST`.

**Model recommendation.** High.

**Verify.** A four-time montage beside the present borrowed day.

**⚠ Traps.** The biome has no towns, so nothing on the ground is lit at night. The moonlight alone must
show the mesas.

## B8 ☑ The islands' four skies

**Landed.** `islands_profile.json` lists `day` (day, first, so a plain stage flies it), `dawn`, `dusk` and `night`, each
a weather file `islands_<state>_weather.zrd.json` with a cloud layer at 1500 to 2500 m. Day keeps the borrowed C3 sun's
bearing of 135 and raises it to 35 degrees, under a blue haze (190, 212, 232) and a deep zenith, fog 900 to 7000 m in
place of C3's grey 1000 to 4500 m. Dawn is clear, with no `VALLEY_MIST`: the sun 8 degrees up at bearing 75, gold
(255, 214, 172), a pink haze (232, 200, 196), fog 500 to 7000 m, Original's world light 0.83. Dusk: the sun 6 degrees up
at bearing 255, orange (255, 160, 100), an orange haze (232, 144, 112) under a magenta-violet zenith (96, 56, 128),
fog 500 to 7000 m, `SUNLIGHT_DIFFUSE` 0.8 and `SUNLIGHT_AMBIENT` 0.35, so Original's world light is 0.72. Night is
Appalachia's level: the moon 38 degrees up at bearing 200, a slate haze (46, 58, 84), fog 1200 to 9000 m kept in
Enhanced, `SUNLIGHT_DIFFUSE` 0.6 and `SUNLIGHT_AMBIENT` 0.22 in a silver blue, world light 0.5. The fog key: night 0.22,
dusk 0.63.

`islands_lighting.json`: the borrowed mission's `IA1` block, which a biome sky never reads, becomes `DAY`. `DAWN` and
`DUSK` raise the Enhanced energies, put the base block's blue sky tint back to white and tint the volumetric clouds
pink and orange; `NIGHT` caps the moon at sun 1.2 and ambient 1.6 (Appalachia's 2.2 left the sea a bright turquoise),
saturation 0.5 and dark clouds. Every non-day block sets `vegetation_light` (0.5 at dawn, 0.35 at dusk and night).
`islands_cloud_shadows.json` gains a `clouds` layer (coverage 0.05, size 1100): with the default cover the new layer
overcast the whole sky. No C# and no water constant changed.

The sea, at each time: Enhanced reflects each sky, the sun's glitter shows at dawn and dusk and the moon's at night at
`NightSunSpecular`'s level, and its horizon meets the haze softly. Original's sea is C3's sheet, dimmed by the world
light alone, so it stays teal under every sky and meets the haze in a sharp line at a low pose, as under the borrowed
day; the shorter Original fog takes the haze colour onto the far sea. Surf, foam, reefs, shallows and the beaches do
not glow at night; the jungle and palms darken with the ground. With the volumetric clouds off, night keeps the same
level.

Captures: `.scratch/B8/cap/<enhanced|original|noclouds|seed2>/`, montages `.scratch/B8/montage_enhanced.jpg` and
`montage_original.jpg` (borrowed day, dawn, day, dusk, night; five poses and a seed 2 overview).

**Verified.** The agent's runs: the biome, sky, weather, flare and cloud unit classes (106 tests), eleven moonlit,
flare, ocean, career and generated world suites, and `-Quick` (2176 units, 14 engine suites). The montages of both
graphics modes were reviewed.

**Original approach (kept for reference).**

**Goal.** Waimea's islands fly their own dawn, day, dusk and night.

**Evidence (confidence: direction-sound, the values TUNE).** `islands_profile.json` has an empty sky list
and borrows C3's.

**Approach.** As B7, with a clear dawn. The sea is most of the frame, so tune it at each time.

**Model recommendation.** High.

**Verify.** As B7, with poses low over the water toward the sun and toward the moon.

**⚠ Traps.** Night lowers the sun's specular (`NightSunSpecular`) because a moon's glint stands out on a
dark sea. Check whether surf and reefs glow at night.

## B9 ☑ The Plains' four skies, with windows and street lights

**Landed.** `plains_profile.json` lists `day` (day, first, so a plain `--stage` flies it), `dawn`, `dusk` and `night`,
each a `plains_<state>_weather.zrd.json`. Day keeps the borrowed C2 day's world light (`SUNLIGHT_DIFFUSE` 1.1, `AMBIENT`
0.5) and warm ambient, with a pale dusty blue haze (204, 212, 228) under a pale zenith, the sun 55 degrees up at bearing
125 and fog 900 to 10000 m, where C2's was 2100 to 2400 m. Dawn is clear: the sun 7 degrees up at bearing 95, a peach
haze (228, 204, 196) under a soft blue zenith, no valley mist. Dusk: the sun 5 degrees up at bearing 265, warm (255, 164,
100), an orange haze (224, 150, 108) under a purple zenith (62, 56, 122), 0.8 and 0.35, so Original's world light is
0.72 of the day's. Night: the moon 38 degrees up at bearing 160, Appalachia's night light (0.6 and 0.22 in pale blue,
Original's world light 0.5), a haze (42, 52, 78) of 0.21 by the rig's key under a near-black zenith, fog 1400 to
10000 m. `plains_lighting.json`'s `ZONE1` is the day's tune, its sun tint back near white since the files no longer
carry C2's blue sun; `DAWN`, `DUSK` and `NIGHT` follow Appalachia's blocks. Night's tune turns the sun and the sky blue
(`sun_r` 0.85, `sun_b` 1.2, `sky_r` 0.85, `sky_b` 1.2), since the Plains' pale ground stayed beige under Appalachia's
white moon, and its grade only acts with Post-processing on.

The lights needed no data: the Plains farms' and town's `house`, `town_house_a`, `town_house_b` and the three stores
already have panes, a derelict `house_derelict` has none and stays dark, and each town's six `street_lamp`s stand on
alternate sides of its main street (five on seed 1's western town, where one place is not clear). The farm fences (`GeneratedFences`, the
Plains alone lays them) were unshaded standard materials, so at night they glowed at their day brightness, orange
under Enhanced's night exposure. They now draw a small unshaded shader times `csky_vegetation_light` and the world
light, as the forest does; both are 1 in a white-lit day zone, so a day frame is unchanged.

The crops: the near wheat cards, the field ground and the far fields darken alike at dusk and night, and no field
glows at the hand-over. A field keeps its hue at night (young wheat reads green-grey, ripe wheat tan), and in Original,
which has no night grade, the ground keeps its day colours at half the light, as Appalachia's does.

Captures: `.scratch/B9/cap/<enhanced|original>/<borrowed|dawn|day|dusk|night>/`, `cap/noclouds/night`, seed 2 in
`cap2/`; montages `.scratch/B9/montage_enhanced.jpg` and `montage_original.jpg`.

**Verified.** The agent's runs: the biome, sky, weather, farm, settlement, fence and light unit classes (240 tests),
thirteen model, light, flare, moonlit and career suites, and `-Quick` (2176 units, 14 engine suites). The montages of
both graphics modes were reviewed.

**Original approach (kept for reference).**

**Goal.** Amarillo's Plains fly their own dawn, day, dusk and night, with lit farms and towns.

**Evidence (confidence: direction-sound, the values TUNE).** `plains_profile.json` has an empty sky list
and borrows C2's. It lays two to four towns and farms with a derelict share.

**Approach.** As B7, with a clear dawn, plus A4 and A5 on its farms and towns.

**Model recommendation.** High.

**Verify.** As B7, with a town and a farm at night.

**⚠ Traps.** The crops are drawn by several layers. Check that each darkens alike at night.

## B10 ☐ The second look verdict

**Goal.** The user has accepted twelve skies.

**Evidence (confidence: traced).** None of the 30 shots in `analysis/goldens/manifest.json` flies a generated
world, so no golden moves and none guards these skies. The pinned values that do move are in
`CSVM.Tests/BiomeProfileTests.cs`: the borrowed biomes' light tables, the list of sky states and the
sky each biome flies.

**Approach.** Ask for a verdict per biome. Add the profile check that every biome lists all four times.

**Model recommendation.** Medium.

**Verify.** The complete battery, with no golden moved.

**⚠ Traps.** A moved golden is a defect here, never a re-pin.

# Wave C, the career

## C11 ☑ The time roll, the board line and the night pay

**Landed.** `ContractModifiers.SkyOf` rolls a generated contract's time on the `"modifiers"` stream at draw 1000
against `CareerTunes.TimeChances` (day 0.4, dawn, dusk and night 0.2 each), then one of the biome's skies of that time
at draw 1001. `Roll` puts it on the modifiers as `Sky` (with `Time` and `RolledNight`) and rolls no chapter weather on a
generated world; no present draw moved, and every chapter contract's modifiers hash the same as before over a fixed
seed set (`CareerTimeRollTests`). A biome with no sky of the rolled time flies, shows and pays its default day; one
with no sky at all (the desert, islands and Plains until Wave B) gives no sky and flies its chapter's weather by day,
so no Wave B fallback is needed. A unique contract, a scenario, an event sortie and an air race roll no time and fly
the default day. `CareerSorties.SortieOf` carries the rolled sky's name in `CareerSortieSpec.Sky`, which `CareerCoop`
writes for a guest, and `WorldSpec.SkyState` flies it, so `BiomeProfile.SkyTune.Roll` is gone. A rolled night pays
`WeatherFeeShare` and adds `WeatherThreatShift` (`Fee`, `Threat`); `CareerDirector` sets `MissionSpec.RolledNight` only
when the night rolled is the sky flown (a `--sky=` override pays nothing), and `SortieResult.NightFlown` carries it to
`CareerState.CompleteSortie`. The board's terms line adds `; Dawn`, `; Dusk` or the existing `; Night`, and the
briefing's known threats `Dawn`, `Dusk` or `Night` (en lines only). La Push and Manhattan keep their night line, fee
and threat. A saved contract stores no modifier, so a generated offer or accepted contract shows its new time and
loses its borrowed weather line at the next look. `--menu=career:contracts-dusk|contracts-night|briefing-dusk|briefing-night`
pose them. Shaped for C12 and C13: a launch passes a sky by setting `CareerSortieSpec.Sky`.

**Verified.** The agent's runs: the career, biome profile and session spec unit classes (1485 tests), eleven career
and co-op suites, 13 goldens unmoved, and `-Quick` (2175 units, 14 engine suites). A fingerprint of every chapter
contract's modifiers, taken before the change, holds after it. The board and briefing captures at dusk and night were
reviewed.

**Original approach (kept for reference).**

**Goal.** A contract over a generated world rolls its time, shows it and pays for a night, and the sortie
flies what the board says.

**Evidence (confidence: traced).** `ContractModifiers.Roll` is the one place the board, briefing, fee,
threat and session compute modifiers. `CareerDirector` logs the biome's sky but still passes the borrowed
weather on as `MissionSpec.WeatherMission`, and `CareerState` pays `WeatherFeeShare` when
`WeatherFlown` is set from it.

**Approach.** Roll the time in `ContractModifiers`, on a new fixed draw index, for a contract whose
`Generated` is set. The sky within that time is a second draw. No chapter weather is rolled there. Night
reuses the weather's fee share and threat shift. Contracts over chapters keep every present draw. Show the
time on the offer line and the briefing, with new lines in `CSVM/data/text` for en, de and ja (career
lines en only, until #615).

**Model recommendation.** High: it moves money and saved offers.

**Verify.** Unit tests: the odds over many seeds, the fee and skull on a night, C1B and C5 unchanged, and
every chapter contract's modifiers unchanged for a fixed set of seeds. A suite compares the board's time
with the sky flown, for a solo player and for a co-op guest.

**⚠ Traps.** Never draw on the generator's `"mission"` stream, and never renumber the existing draws.
The fee is computed again at the debrief, so the result must carry that a night was flown. A contract
accepted before this change will show its new time, which is acceptable.

## C12 ☑ Air races at any time, with floodlit gates

**Landed.** `ContractModifiers.Roll` gives an air race its time by the same `SkyOf` draw a contract uses, with C13's flag,
generalised and renamed `Unpaid`: a race's or a scenario's night pays no `WeatherFeeShare` and adds no skull, while the board
and briefing name the time as for any contract. A race over a chapter rolls nothing, as before. The race launches as a Stunt
Race with no `CareerSortieSpec`, so `SessionSpec.WithCareerRace(secondChances, sky)` carries the sky's name in
`WorldSpec.RaceSky`, which `WorldSpec.SkyState` resolves beside `CareerSortieSpec.Sky`: the host passes its seated sortie's
`Sky` (`Launcher.StartCareerFromMenu`), and a co-op guest the word's `sky` (`CareerCoop.GuestSpec`). An Instant Action,
multiplayer or `--stunt` race sets neither and flies the biome's default day unless `--sky=` asks. The gates: the course
shader gains a `lit_floor` uniform, and `CourseVisuals.Build(litFloor:)` sets it on every gate and cue material when
`CourseVisuals.LitFloor(WorldSpec.SkyTime)` is over 0, that is, under a generated world's dusk (0.64) or night (0.43), both TUNE.
The sun term is held at the floor, so the gates, the start cone, the wrong-side cross and the next-gate fill keep near their
day colours. By day, at dawn and over every original chapter no material is touched. **Decided:** the floor applies over
generated worlds only; races on C1B and C5 keep their gates exactly as drawn, so no frame of an original chapter moves.
A course draws no furniture on another material: the pylons, towers, zeppelin rings with their hull, the start cone and both
cues are all this one shader. At night the HUD's gate bracket and label read as by day, and the zeppelin hull over a ring
reads floodlit white, which marks the ring from a long way off. The floodlit gates read somewhat brighter than the desert's
day gates, whose low sun leaves the pylons grey; the floor is a TUNE for the user's look verdict.

**Verified.** The agent's runs: the course, stunt race, career, session spec and scenario unit classes in every tier
(1848 tests), ten race, course and co-op race suites, and nine bot fields (three courses by day, dusk and night) with
identical standings and times. Day frames and C1B's are bit-identical before and after the floor. The montages of both
graphics modes were reviewed.

**Original approach (kept for reference).**

**Goal.** A career air race over a generated world flies at its rolled time, and its gates read at night.

**Evidence (confidence: traced).** An air race returns early from `ContractModifiers.Roll` and launches as
a Stunt Race with no `CareerSortie`, so `WorldSpec.Sky` has no seed to roll on. Every gate is drawn by
`CourseVisuals`' one unshaded shader, lit by the zone's sun term.

**Approach.** Roll the time for a race with no bonus or skull, and carry it on the race's launch. In the
gate shader, hold the light term at a floor at dusk and night.

**Model recommendation.** Medium.

**Verify.** A night race on the desert, Plains and Appalachia courses: the next gate reads from one gate
away. Bots finish as they do by day. By day no frame moves.

**⚠ Traps.** The floor must not change the wrong-side cross or the next-gate fill, which use the same
shader. Races on C1B and C5 are original night worlds; their gates take no floor (decided, above).

## C13 ☑ A time choice in the scenario editor

**Landed.** `Scenario.Time` (dawn, day, dusk or night, default day) is read from and written to `world.time`, written
only off day, so a file without it round-trips byte for byte and keeps its hash. An unknown time is refused by path
(`world.time: unknown time "noon"`), and a time on a chapter is refused as a seed there is (`world.time: a chapter's
world takes no time`). The file stores the time, and `Scenario.Sky` resolves it at launch to the biome's
`SkyTune.Default(time)`, else its day, null over a chapter, so a later weather sky moves no file and the three biomes
without a night yet fly their day with no code change. `ScenarioTestFlight.SpecOf` sets `CareerSortieSpec.Sky` from
it. On the board, `ContractModifiers.Roll` gives a scenario's unique contract its file's sky (through
`UniqueContracts.ScenarioOf`) with the `Unpaid` flag, so `CareerSorties.SortieOf` carries it to the solo session
and to a co-op guest (`CareerCoop`'s `sky`), and `WorldSpec.SkyTime` (which C14 reads) is the authored time. The board's
terms line and the briefing name the time: their night clause now reads `Time is Night` instead of `RolledNight`. An
authored night pays no `WeatherFeeShare` and adds no skull, since `RolledNight` is false under `Unpaid`: the author
sets the fee with the night (decision 8 pays a rolled night only). `ScenarioEditorScreen` shows a **Time** option list
under the world row on a generated map only, built like the Job row; switching to a chapter resets it to day.

**Verified.** The agent's runs: the scenario and career unit classes in every tier (1291 tests), four scenario suites,
13 goldens unmoved, and `-Quick` (2180 units, 14 engine suites). The editor's capture was reviewed beside one without
the control.

**Original approach (kept for reference).**

**Goal.** A scenario's author picks its time on a generated map, and an edit elsewhere never changes it.

**Evidence (confidence: traced).** `ScenarioTestFlight.SeedOf` hashes the scenario's text into the
contract seed, and the sky is rolled from that seed. `Scenario` has no time field.

**Approach.** An optional time on `Scenario`, read, checked and written with the file, defaulting to day.
A control in `ScenarioEditorScreen`, shown on generated maps only. The launch takes the scenario's time
instead of a roll.

**Model recommendation.** Medium.

**Verify.** Unit tests: round trip, a file without the field flies by day and keeps its hash, an unknown
time is refused with a reason. One flight from the editor at night.

**⚠ Traps.** A scenario offer is withdrawn when its file's hash changes, so an old file must not be
rewritten on load. Add no sentence explaining the control.

## C14 ☑ Shorter AI, turret and flak ranges on a career night

**Landed.** `CareerDirector.SightOf(spec)` is the one source of the factor: `CareerTunes.NightSight` (0.6) for a
career sortie whose generated world flies a `SkyTime.Night` sky or whose chapter is a night world in
`career_weather.json` (C1B, C5), and 1 for a day, dawn or dusk career sortie, a career air race and every other mode.
A co-op guest computes it from the same spec fields, so it matches its host. Scaled on a career night: the career's
pilots' attack range (`InstantActionRuntime.ApplyActorVolumes`, 10000 m to 6000 m) for enemies, rebels, third parties
and wingmen (`Opposition`, `GangFlight`); an airframe's 2000 m attack range from `AiFlightAssembler.ApplyRanges` to
1200 m (`FlightRosterInputs.Sight`), which an allied third party or camera escort keeps; a scenario flight's default
engage range, 2000 m to 1200 m (`Opposition.EngageOf`), while an engage the author wrote stands; and the session's one
`TurretDefs` copy (`TurretDefs.ScaleDetection`), read by every carried, emplaced, zeppelin-mounted and flak gun of both
sides. Unscaled, as distances that are not noticing a target: activation and return ranges, the escort and cover
leashes, a scenario's leash, a recon net's wake distance and tether, the zeppelin broadside's firing range, the
smuggling watchers (height only) and the career's staging distances.

Every career job at night still meets its enemies. `CareerNightSightTests` generates each job Appalachia flies over
twelve seeds: every non-raid job's enemies wait within 6000 m of the gang's start, waypoints, centre, targets, hulls or
pickup (patrol 3946 m, strike 3600 m, bounty 4674 m, duel 1000 m, zeppelin assault and cargo raid 3600 m, smuggling
3494 m, train attack 3600 m), and a raid's raiders (defence, client defence, escort, ground defence, rescue, train
defence) fly in on the centre the gang defends. A recon net wakes on its own 1000 m (500 m low) from its centre, so
the recon trap does not apply. A scenario and an event sortie take the factor from the spec as any sortie does.

**Verified.** The agent's runs: the career, AI, turret, scenario, roster and flak unit classes (2065 tests), 28 career,
Instant Action, turret and AI suites with the new `career-night-sight`, and `-Quick` (2175 units, 14 engine suites).

**Original approach (kept for reference).**

**Goal.** In a career sortie at night, both sides notice targets at 60 % of their range.

**Evidence (confidence: traced, the 60 % TUNE).** Pilots admit targets inside `AiModeMachine.AttackRange`,
2000 m, set in `AiFlightAssembler.ApplyRanges`. Turrets and flak use `Def.DetectionRange` in
`TurretController`. A pilot also drops a standing target beyond its attack range
(`AiTargetRanking.KeepsStandingTarget`).

**Approach.** One career tune, 0.6, applied where a career session sets each range, when the flown sky is
night or the chapter is a night world. Every other mode passes 1. A range a scenario's author set on a
flight stands as written. The default one is scaled.

**Model recommendation.** High: it changes combat.

**Verify.** Suites: 1200 m on a career night on a generated world and on C5, 2000 m in the campaign and
Instant Action on C5, and the turret's range the same way. A full night sortie still ends: enemies and
wingmen find each other.

**⚠ Traps.** 2000 m is decoded, so never change the default itself. Mission patrols wait 1500 to 2000 m
off a recon's checkpoints (`ReconNetOffset`), so at 1200 m a recon's enemy may never notice the player.

## C15 ☐ Documentation and closing #493

**Documentation done, closing owed.** Read against the code: `docs/generated-biomes.md` "A biome's sky" lists each
biome's four states, the default rule, the moon's 7.5 degrees, the dusk and dawn glare, the window colours and
distances, the lamps and the floodlit gates, and gains "A second sky in a time" (the #639 recipe: append after the
time's default, keep the order, the career's split, no pay, the dark-day-state shader hazard). `docs/career-mode.md`
gains "Time of day" (the roll and odds, board and briefing, the night share and skull, races, scenarios, event
sorties, C1B and C5, the night sight and what it does not scale), and its air race row, roadmap and generated-worlds
sky step are corrected. Also corrected: `docs/cli.md`'s `--stage=generated` sky, the scenario guide and format's
night engage wording, the BiomeProfile (`sky` key), Spec (`RaceSky`), Launch (`GlareOf`), Session (chapter weather)
and UI (briefing dawn and dusk) architecture entries, `docs/org/weather.md`'s night rule, and PROJECT_CONTEXT.md's
status line. Remaining: A6's and B10's verdicts, then the closing commit closes #493, deletes this file and clears
the "Current status" pointer, and the complete `.\scripts\RunTests.ps1` gates the landing.

**Goal.** The docs say what is, and #493 is closed.

**Evidence (confidence: traced).** `docs/generated-biomes.md` "A biome's sky" describes a list of names
rolled evenly. `docs/career-mode.md` says time of day is not rolled and lists #493 as open.

**Approach.** Update both, the architecture entries, `docs/cli.md` for `--sky`, and the scenario editor
guide. Add the recipe for a second sky in a time, for the weather follow-up.

**Model recommendation.** Medium.

**Verify.** The content gate and the complete `.\scripts\RunTests.ps1`.

**⚠ Traps.** Docs carry no dates and no account of what changed.
