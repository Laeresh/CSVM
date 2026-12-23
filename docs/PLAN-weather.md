# Weather: cloud cover, rain, storm and sandstorm as an overlay on any sky

**ACTIVE PLAN** (written 2026-12-19). It sits in `docs/`, which by this repo's convention makes it
a live plan. PROJECT_CONTEXT.md's "Current status" names it once its first item starts. When every
item lands, the closing commit deletes this file, records the completion in its message, and clears
the "Current status" pointer; any live prose linking this file by path is unlinked in the same
commit.

This plan delivers #639 in a wider shape than the issue first described. Weather is a second axis
beside the time of day: one of seven kinds (clear, light cloud, medium cloud, heavy cloud, rain,
storm, sandstorm) is applied as an overlay to whatever sky the sortie already flies. A kind is one
record of factors in a shared table, so no weather needs a sky file of its own and every kind works
at dawn, day, dusk and night. The kind is rolled on a career contract's seed, picked in the scenario
editor, or named with a `--weather=` flag. The four generated biomes and the original chapters
outside the campaign take it.

Out of scope: the campaign's skies, which stay as authored; snow; rain on the canopy glass;
turbulence or any other force on aircraft; lightning damage; a weather choice in
the multiplayer or free-flight host menu; a weather lab. The sandstorm as a moving dust wall is #654
and is not part of this plan.

The plan's content comes from a grilling session on #639. That session read #639's body and the
data and code cited in each item's Evidence. #639 was re-verified still open against the tracker
(state open) and against the data: every biome profile lists exactly one sky per time and none
names a weather. The session read no code for the items whose Evidence says so.

## Milestone goal

- A generated biome or a chapter flies any weather kind its map lists, at any time of day, under
  both graphics modes.
- A career contract rolls its weather on its seed, the board and the briefing name it, and the
  sortie flies what the board says.
- Rain, storm and sandstorm shorten AI sight inside the weather and pay a hazard share.
- A scenario saves a weather, and `--weather=<kind>` flies one for a capture or a test.
- Rain, wind and thunder are heard.

**A sortie that names no weather looks exactly as it does today.** Unnamed means light cloud on a
biome and "as authored" on a chapter, both of which apply no change, so saved scenarios, plain
launches and every golden keep their sky.

## Decisions (2026-12-19)

| # | Question | Decision |
|---|---|---|
| 1 | How does weather relate to the time of day? | **An overlay on the time's sky.** One record per kind is applied on the biome's existing dawn, day, dusk or night file. No sky file per weather. |
| 2 | Where is a weather chosen? | **Career roll, scenario editor, CLI flag.** Not the multiplayer or free-flight host menu. |
| 3 | Which biomes get rain and storm? | **Appalachia and islands.** Plains and desert stay dry and get the sandstorm instead. The cloud covers go everywhere. |
| 4 | What makes a storm more than rain? | **Lightning flashes and thunder**, on the darkest cloud tune with heavier rain and stronger wind. No bolt geometry, no strike damage. |
| 5 | Does weather change play? | **Shorter AI sight only.** Rain, storm and sandstorm scale the notice range through the path night uses. Cloud covers are look only. No new flight physics. |
| 6 | Does bad weather pay? | **A fee share per bad weather**, stacking with night's. No threat shift. A flag override pays none, as an overridden night pays none. |
| 7 | How are the odds set? | **One weight per kind in each biome's profile**, and the same list says which kinds the biome has. Start: clear 35, light 20, medium 15, heavy 10, then rain 13 and storm 7 (appalachia, islands) or sandstorm 20 (plains, desert). |
| 8 | What is a sandstorm made of? | **A low sand-coloured fog layer with blowing grit** and a dimmed orange sun, which a pilot climbs out of into clear air. The moving dust wall is #654. |
| 9 | What is "clear"? | **A new, cloudless sky.** Today's scattered cumulus is "light cloud"; medium and heavy go up from it. |
| 10 | What flies when no weather is named? | **Light cloud**, which is today's look, so nothing existing changes. |
| 11 | Where do a kind's look values live? | **One shared table of factors for all biomes.** Only the sandstorm's dust colour is set per biome. |
| 12 | Does weather make sound? | **A rain loop, a wind loop and thunder claps, CC0 only.** Candidates are searched for and the user picks by ear before anything ships. |
| 13 | Start values for sight and pay? | **Rain 80 % sight and +5 % fee, storm 60 % and +10 %, sandstorm 50 % and +10 %.** Sight shares multiply with night's 60 % down to a floor of 40 %, fee shares add to night's 15 %. All are tunes. |
| 14 | Where does the sight cut apply? | **Only when the watcher or the target is inside the weather.** Inside means below the dust layer's top for a sandstorm and below the cloud layer's top for rain and storm. |
| 15 | Do chapters take weather? | **Yes, outside the campaign.** The campaign's skies stay as authored. |
| 16 | What does a chapter offer? | **"As authored" by default, plus clear, medium, heavy, rain and storm.** No sandstorm on any chapter. An overlay multiplies the mission's authored fog and light. |
| 17 | What does Original graphics show? | **Everything, cloud cover included.** The original's cloud puffs are reworked so their count and tint follow the cover. |
| 18 | Do career jobs on chapter maps roll the overlay? | **Yes, on top of their mission sky.** The board names both. |
| 19 | Chapter job odds? | **Islands' weights per chapter in `career_weather.json`**, with "as authored" in light's place. A mission sky that already authors fog or rain rolls no overlay. |
| 20 | What happens to a career in progress? | **Its open contracts gain a weather after the update**, since the new draw reads the existing seeds. Accepted. |
| 21 | How does a co-op guest get the weather? | **From the contract seed or scenario it already receives.** Nothing new is sent. |
| 23 | Does a storm draw lightning bolts? | **Yes, a visible bolt with each flash**, between the deck and the ground at the flash's bearing and distance. This replaces decision 4's "no bolt geometry". A bolt damages nothing. |
| 24 | How often does a storm strike, and may flashes overlap? | **Often, and yes.** 8 strikes a minute, each of one to three overlapping flashes close together. With Reduce Flashing on: single flashes, half as many strikes, at least 2 s apart. |
| 22 | Do career air races roll bad weather? | **Yes, every kind their biome lists**, storms and sandstorms included. A race pays no hazard share, since a race contract is unpaid. |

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

### Wave A, the overlay and its looks

1. ☑ The weather kinds table, the overlay on a base sky, and `--weather=`
2. ☑ Cloud cover steps under Enhanced graphics: clear, light, medium, heavy
3. ☑ Rain
4. ☑ Storm: the darkest cloud, heavier rain, wind and lightning flashes
5. ☑ Sandstorm: a low dust layer with blowing grit
6. ☑ Original graphics: the cloud puffs follow the cover
7. ☑ Chapters take the overlay on their authored weather
18. ☑ Visible lightning bolts

### Wave B, sound

8. ☑ CC0 rain, wind and thunder candidates, picked by ear
9. ☑ The rain loop, the wind loop and thunder after each flash

### Wave C, career

10. ☑ Biome contracts roll a weather on their seed
11. ☑ Chapter jobs roll the overlay on top of their mission sky
12. ☑ The board and the briefing name the weather
13. ☑ Hazard fee shares
14. ☑ AI sight is cut inside the weather

### Wave D, authoring and close

15. ☑ The scenario editor's weather field
16. ☑ A co-op guest flies the host's weather
17. ☑ Look round and player documentation

## Dependency and parallelism notes

A1 blocks everything: every other item reads the kind off the spec and the shared table. A2 to A5
each add one kind's look and can run in parallel after A1, except that A4 needs A3's rain and A2's
cover path. A6 needs A2, since it mirrors the cover steps on the faithful path. A7 needs A1 and is
independent of A2 to A6 in code, but its capture is only meaningful once they exist.

B8 has no code dependency and can start at once; it ends on the user's pick. B9 needs B8's files and
A4's flash timing.

C10 needs A1. C11 needs C10 and A7. C12 and C13 need C10. C14 needs A1 and the layer heights that A3
and A5 settle. D15 needs A1 and A7. D16 needs C10 and D15. D17 is last.

File contention: A2, A4 and A6 all touch the cloud code (`VolumetricClouds.cs` and the faithful puff
path), and A3, A4 and A5 all touch `WeatherRig.cs` and `Precipitation.cs`. Do not run two of those
in parallel worktrees without a stated file boundary. C10 to C13 all edit `ContractModifiers.cs` and
`CareerTunes.cs` and run in order.

---

# Wave A, the overlay and its looks

## A1 ☑ The weather kinds table, the overlay on a base sky, and `--weather=`

**Landed.** The kinds are `BiomeProfile.WeatherKind` (`CSVM/src/Mech3/BiomeProfile.cs`): `Authored`, `Clear`,
`Light`, `Medium`, `Heavy`, `Rain`, `Storm`, `Sandstorm`, spelled lower case in files and the flag (`KindNamed`,
`NameOf`). `ChapterKinds` is a chapter's set, `authored` first. Each biome profile's `sky.weather` weighs its kinds
with decision 7's start values, and `sky.dust_colour` is the sandstorm's dust (plains and desert; null on the wet
biomes). `CSVM/data/weather_kinds.json` holds one flat record per kind but `authored`, parsed into
`WeatherState.Overlay` (`CSVM/src/Effects/Weather.cs`): `cover`, `fog_range`, `fog_altitude`, `sun`, `ambient`,
`wind` and `sun_tint` are factors on the flown sky, `rain`, `lightning` and `grit` are amounts (0 none), and `dust_sight`
(A5's, in place of the `dust` flag this item landed) says a zone's fog takes the biome's dust colour. A key left out keeps the sky, so `light` is `{}`, and `Parse`
refuses a table where it is not the identity. `WeatherState.ApplyOverlay` lays a record over every zone and the
wind and records `Kind` and `Overlaid`. The one application point is `WeatherRig.LoadWeather`
(`CSVM/src/Session/World/WeatherRig.cs`), right after `SetNight`: every zone apply, fog write, dome and the wind
built after it read the overlaid state, and `WeatherRig` is otherwise unchanged. The spec carries
`WorldSpec.WeatherAsked` (`--weather=`), `WorldSpec.WeatherKinds` (the map's offered set: the profile's on a
biome, `ChapterKinds` on a chapter, none in the campaign, on `--stage=empty` or a biome with no own sky) and
`WorldSpec.Weather`, the kind flown (`CSVM/src/Spec/WorldSpec.cs`). A kind the map lacks is a spec warning and the
default flies. Because both paths of `SkyStage` go through `LoadWeather`, the overlay already applies to a chapter
named with `--weather=`; A7 owns its zones, its whiteout band and `FOG_STATE`. Values are TUNE first guesses.
The night trap is closed by construction: the overlay never touches `Night` or `Moonlit` and never darkens a fog
colour, and the dust colour is laid only on a zone not marked night. The readers that decide night are
`WeatherRig.IsNightZone`/`IsNightSky` (the `Night` mark, else `Moonlit`, else sRGB fog luminance under 0.25) and the
shaders' `csky_night_fog` (linear fog luminance under 0.0508, in `csky_atmosphere.gdshaderinc`, read by
`SceneBuilder`, `CityModels` and `FogVolumeClutter`); `WeatherOverlayTests.ADimmingKindNeverMovesNight` pins both
for heavy, rain and storm by day and by night and for the sandstorm. Tests: `CSVM.Tests/WeatherOverlayTests.cs`.

**Verified.** The complete battery on the merged plan tree is green: 11385 unit tests passed, 612 engine
suites passed with engine errors clean, and all 13 goldens are hash-identical against baseline `ec5062557`, which
is the proof that a launch naming no weather is unchanged. The release tier (17 further shots and its suites) did
not run. Three captures of plains at day (none, heavy, sandstorm) show the fog, light and dust applied; they show
neither cloud cover, which is A2's, nor the climb out of the dust layer. No in-engine test flies `--weather=` on a
chapter; that is A7's.

**Original approach (kept for reference).**

**Goal.** A generated stage launched with `--weather=<kind>` flies its time's sky with that kind's
factors applied, and a launch without the flag is unchanged. A kind the map does not list is
reported and the default flies.

**Evidence (confidence: lead-only).** A biome's sky is one full weather file per time:
`CSVM/data/generated_tiles/<biome>_profile.json` lists `sky.states` (plains line 170), and each
state is a `<state>_weather.zrd.json` beside it holding `WIND`, `CLOUD_LAYER`, `SKY_ZENITH` and a
zone's `FOG_COLOR`, `FOG_RANGES`, `FOG_ALTITUDE` and `SUNLIGHT_*` keys
(`plains_day_weather.zrd.json`). `BiomeSky.Weather` loads it into a `WeatherState`
(`CSVM/src/Session/World/BiomeSky.cs`), and the chosen state rides the spec as `World.SkyState` and
`World.SkyTime` (`CSVM/src/Spec/WorldSpec.cs`). `--sky=<state>` is the existing flag of the same
shape (`docs/cli.md` line 169). The session did not read how `WeatherState`'s values reach the fog
and the light, so where the factors are applied is open. Settled: `WeatherRig.LoadWeather`, after `SetNight`
(see Landed).

**Approach.** Add the kind to the world spec beside the sky state. Add one shared data file of seven
records, each a set of factors on the base sky: cloud cover, fog range scale, sun and ambient scale,
rainfall, wind, and for the sandstorm a dust layer. Light cloud is the identity record. Each biome's
profile lists the kinds it has (the weights of C10 are that list). Apply the record to the loaded
`WeatherState` once, so `WeatherRig` runs unchanged. Add `--weather=<kind>`, parsed and reported the
way `--sky=` is. This item lands the table, the spec field, the flag and the fog and light factors;
A2 to A5 fill in each kind's cloud, rain and dust. Settled: `CSVM/data/weather_kinds.json`.

**Model recommendation.** Opus.

**Verify.** `WeatherOverlayTests.LightCloudChangesNothing` pins the identity on every biome sky; the goldens-only
pass pins that no named weather moves no shot. The capture pair is plains day with and without `--weather=sandstorm`;
a capture per kind is A2 to A5's.

**⚠ Traps.** `WeatherRig.IsNightZone` reads a dark fog colour as night (#639), so a kind that
darkens the fog by day would light as night. Night comes from the sky's time
(`WeatherRig.cs` lines 1608 to 1609 set it from `World.SkyTime`); check every other reader of the
fog colour. The factors are look values and every one is TUNE.

## A2 ☑ Cloud cover steps under Enhanced graphics: clear, light, medium, heavy

**Landed.** A weather record's cloud cover is two keys of `CSVM/data/weather_kinds.json`, parsed into `WeatherState.Overlay`
(`CSVM/src/Effects/Weather.cs`). `cover` is the scattered heads' cover in steps over the sky's own: 0 is cloudless, 1 the sky's
own, and each unit past 1 adds `CloudShadowPattern.CoverStep` (0.1) to the cloud tune's coverage, the same step on every biome.
`deck` is a closed overcast deck under the heads, as a multiple of a deck chapter's density, 0 for none. The values are clear
`cover` 0, light the empty record, medium `cover` 2.5, heavy and rain `cover` 3.5 with `deck` 2, and storm `cover` 3.5 with
`deck` 2.5. Every one is a TUNE first proposal.
The weather picks the volumetric tune. `WeatherState.CloudLookOver` returns `None` (a cloudless kind), `Scattered`
(`ClearPreset`), `Deck` (`DeckPreset`) or `Storm` (`StormPreset`) by the kind laid over the sky, and by the mission's own deck and
precipitation where none is laid, so a sky with no kind picks what it always did and a kind's own rain is no storm.
`VolumetricClouds` (`CSVM/src/Session/World/VolumetricClouds.cs`) reads the pick as `Picked`: a cloudless kind has no layer
(`LayerOf`), and a kind's deck draws closed (`KindDeckLook`) at `deck` times the preset's `deck_k` and shades the ground through
the globals a chapter's deck uses (`HasDeck` in `PublishGround`). `GameSession.BuildCloudShadow` hands the cover to
`CloudShadow.Cover` (`CSVM/src/Effects/CloudShadow.cs`), which `Publish` lays on the tune as it is written (`Tune.Covered`), so the
heads, their ground shadow and the flat pattern follow one coverage and the cloud lab still edits the sky's own. A cloudless
kind casts no cloud shadow. A kind with more cover casts the heads' shadows on any map. Under a kind's deck the heads cast none
of their own, so the ground is lit flat. Nothing changes under Original graphics, where neither the slab nor the shadows draw.
Tests: `CSVM.Tests/WeatherCloudCoverTests.cs` and the `weather-cloud-layer` suite (`CSVM/src/Testing/CloudShadowSuites.cs`).

**The cover path, traced.** A biome's `<biome>_cloud_shadows.json` is read by `CloudShadowChapters.Load` in
`GameSession.BuildCloudShadow`. While Volumetric Clouds stands on, its `clouds` block is the session's tune (`CloudShadow.Saved`),
whose `coverage` is 0.1 on plains and desert, 0.05 on islands and 0.035 on appalachia. `CloudShadow.Publish` writes the tune's
edge band, one less the coverage either side of the softness, into the `csky_cloud_shadow_edge` global, and `PatternStands` keeps
it written at no darkness while no shadow draws. The slab reads that global in `csky_pc_cover_lat_gap`
(`CSVM/shaders/csky_cloud_shadow.gdshaderinc`): the pattern's noise is thresholded at the band's middle less a quarter of
`cover_bias`, and `pc_heads_kept` scales the result by `heads_gain` and `cover_max` and thresholds the baked noise with it. The
ground reads the same field: `csky_cloud_sun` takes the darkness times `csky_cloud_cover_lit`, which marches the heads' density
along the sun ray with the `cover_bias`, `heads_gain` and `cover_max` that `VolumetricClouds.PublishGround` writes back as
globals, times `csky_pc_deck_sun`, the deck's share. So one number, the tune's coverage, moves the cloud and its shadow together,
and the deck is a second, separate path.

**Found on the way.** A generated biome draws no cloud shadow under light cloud: `BuildCloudShadow` counts a map cloudy by its
chapter's deck, cloud field or placed clouds, and a generated world keeps none of them (the log reads `cloudy=no` on plains and
islands). Light cloud keeps that, since it must not move. Medium casts shadows because a kind with more cover counts as cloudy.
Whether light should cast them too is a question for the user. The session's lead that the cover value comes from the
cloud-shadows file held; the lead that it reaches the slab as a uniform did not, since it travels as the shadow pattern's edge
global.
The islands' night clouds draw pink while Global Illumination is on, under every weather and under none:
`islands_lighting.json` holds `cloud_r` 0.99 in the biome's `gi` layer, which `LightingTable.For` lays over the night's `clouds`
layer (`cloud_r` 0.33). A2 leaves the file alone, and its islands night captures come with Global Illumination on and off.

**Verified.** The complete battery on the merged plan tree, with A2, A3 and C10 together, is green: 11395 unit tests passed, 613 engine suites passed with engine errors clean, and all 13 goldens are hash-identical against baseline `ec5062557`. The release tier did not run. The contact sheets show four distinct skies on plains and islands at day, dawn, dusk and night; desert, appalachia and every chapter are not captured. The look of the four steps is the user's verdict and is owed, as is the bright horizon fog under a heavy deck.

**Original approach (kept for reference).**

**Goal.** Under Enhanced graphics, clear shows no cloud, light shows today's scattered cumulus,
medium shows broken cloud and heavy shows a closed deck with a dimmed sun. The cloud shadows on the
ground follow the same cover.

**Evidence (confidence: lead-only).** Today's cover is authored per biome in
`<biome>_cloud_shadows.json` (plains: `coverage` 0.26, `clouds.coverage` 0.1), and the layer's
heights in each weather file's `CLOUD_LAYER` (plains 2000 to 2800 m). The volumetric tune is picked
once per biome from three presets (`VolumetricClouds.cs` line 1238:
`Storm ? StormPreset : _hasDeck ? DeckPreset : ClearPreset`), which #639 names as a trap: a storm
needs its own tune. The slab draws under Enhanced alone (`VolumetricClouds.cs` lines 14 and 294 to
322). The session did not read how the cover value reaches the raymarch or the ground shadow. Settled: see "The cover path,
traced" above.
Wiring contract (A1): the cover factor is `WeatherRig.Mission.Overlaid.Cover` (0 clear, 1 light, a TUNE above 1
for medium and heavy), and the kind is `WeatherState.Kind`, both set in `WeatherRig.LoadWeather` before the domes
build; `spec.World.Weather` holds the same kind before any rig exists.

**Approach.** Let the weather record set the cover and pick the tune, in place of the one tune per
biome. Clear sets the cover to zero and draws no layer. Heavy uses the deck path. The ground shadow
reads the same cover.

**Model recommendation.** Fable.

**Verify.** `WeatherCloudCoverTests` pins that clear draws no layer, that light is the identity on every biome's cloud tune, and
the look each kind picks; `weather-cloud-layer` pins the layer and the look in the engine. No golden draws the volumetric clouds,
so the goldens-only pass proves only that the shared session path is unmoved. The captures are plains and islands, seed 1, from
one pose below the layer, one above, one inside and one looking down at the ground: the four steps at day, and medium and heavy
at dawn, dusk and night.

**⚠ Traps.** The four steps are a look judgement and are the user's to make: show a montage and ask
before calling a step done. Light must stay byte-identical to today's sky.

## A3 ☑ Rain

**Landed.** `WeatherState.ApplyOverlay` (`CSVM/src/Effects/Weather.cs`) lays a precipitation block when the record's
`rain` amount is above 0 and the file authors none: the original's RAIN block (`OriginalRain`: `COLOR` 128 gray,
`WIND_DIR` 0, `WIND_VEL` 0.8, `GRAVITY` 3, `ALPHA_GRADIENT` [0.5, 0], from C4/M05 and every RAIN mission) with
`PARTICLES` = 100 x the amount, so rain's 1 is the original's field (4000 streaks) and a storm's 2 is 8000.
`RainLaid` marks it. `PrecipBand` is the band the field fades out through: the `CLOUD_COVER` band as before, or
under overlay rain on a sky with none, the lowest 150 m of the biome's `CLOUD_LAYER` (`RainIntoCloudM`, the cloud
deck's depth), so no rain shows between the heads over the deck. `RainCeiling` is the layer's top (islands 2500 m,
appalachia 2700 m), the one named value C14 and B9 read; it is null when no overlay rain falls.
`WeatherRig.SetupWhiteoutAndPrecip` (`CSVM/src/Session/World/WeatherRig.cs`) passes `PrecipBand` to the unchanged
`Precipitation.Create`. A file that authors its own block (a chapter rain or snow mission) keeps it and its band, and
an overlay rain amount on it adds nothing: one field only. The rain falls at every time of day and under both
graphics modes, since the field is built outside the graphics branch. Tests:
`WeatherOverlayTests.RainIsTheOriginalBlockScaledUnderTheLayer`, `AnAuthoredBlockIsLeftAlone`.

**Verified.** The complete battery on the merged plan tree, with A2, A3 and C10 together, is green: 11395 unit tests passed, 613 engine suites passed with engine errors clean, and all 13 goldens are hash-identical against baseline `ec5062557`. The release tier did not run. Nine captures show the fall below the layer and none above it on islands and appalachia. The fall is the original's density and its streaks are unlit, brighter than the sky at night and faint by day under Enhanced; that look is owed to the user. No in-engine test flies `--weather=rain` on a chapter.

**Original approach (kept for reference).**

**Goal.** Rain falls on appalachia and islands under heavy cloud with shorter visibility, at any
time of day.

**Evidence (confidence: lead-only).** The weather file format already reads rain and snow
(`WeatherState.ParsePrecip`, per #639), and `CSVM/src/Effects/Precipitation.cs` draws the field. No
generated biome's weather file authors precipitation today. The session did not read
`Precipitation.cs` beyond confirming it plays no sound.
Settled: a block needs `TYPE`, `PARTICLES`, `COLOR`, `WIND_DIR`, `WIND_VEL`, `GRAVITY` and `ALPHA_GRADIENT`
(`WeatherState.ParsePrecip`); every RAIN mission authors the same values (C4/M05's `weather.zrd.json`).
Wiring contract (A1): rainfall is `WeatherState.Overlaid.Rain` (0 none, 1 a storm's), already on the state when
`SetupWhiteoutAndPrecip` builds `Precipitation.Create(_weather.Precip, ...)`; the overlay leaves `Precip` null, so a
rain record's precipitation block is A3's to synthesise there or in `ApplyOverlay`. The fog range and light factors
are already applied.

**Approach.** The rain record supplies the precipitation block a weather file would author, plus
heavy's cloud cover and a shorter fog range. Reuse the existing precipitation field unchanged.

**Model recommendation.** Opus.

**Verify.** Unit tests of the synthesis, the goldens-only pass for the identity, and captures below and above the
cloud layer by day and night (see Verified).

**⚠ Traps.** Settled: rain would have fallen at every altitude. `Precipitation` gates on the `CLOUD_COVER` band, which
no biome sky authors, so `WeatherState.PrecipBand` hands it the biome's `CLOUD_LAYER` under overlay rain.

## A4 ☑ Storm: the darkest cloud, heavier rain, wind and lightning flashes

**Landed.** The storm record (`CSVM/data/weather_kinds.json`) flies `sun` 0.25, `ambient` 0.55, `fog_range` 0.35,
`rain` 2 and `lightning` 8. Under Enhanced the storm kind lays `KindStormLook` over `StormPreset`
(`CSVM/src/Session/World/VolumetricClouds.cs`): a dark underside whose thick parts stand darker, under broader heads.
A mission's own rain keeps `StormPreset` as it was, so no chapter's look moves. An eye inside the storm kind's layer
that stands in the cloud's shadow itself (in the deck, in a head, or in clear air under the heads) sees the shadowed
cloud keep `StormMurk` (0.8, a tune) of its ambient light, so the inside of a storm by day is dark grey murk; the
look's occlusion alone leaves a tenth, which is a near-black frame (the march's `amb_murk`, 0 under every other look;
`weather-cloud-layer` pins it). An eye under the layer, over it, or in the sun between the heads sees the look as it
was tuned. Under a night sky `KindStormNightLook` lifts the underside to the brightness of Original's painted storm
sky, since the night's world light would dim the day look to black, and the deck takes `StormNightDeckShare` (0.15) of
its ambient share from the ground. One pair of values serves global illumination off and on. The rain amount is `PARTICLES` =
100 x the amount: a storm's 2 is 8000 streaks against rain's 4000 (`Precipitation.MaxCount` is 10000), and a laid
block keeps the original's `WIND_VEL` of 0.8, so a storm's rain falls as steeply as C2B's. The wind reaches
smoke through `WorldWind` as A1 left it and puts no force on aircraft.

Lightning is `Effects.Lightning` (`CSVM/src/Effects/Lightning.cs`), engine-free: strikes at the record's rate (a
minute) at gaps of 0.3 to 1.7 times the mean. Half the strikes are one flash, three in ten are two and two in ten are
three; a following flash begins 0.05 to 0.45 s after the one before it, within 0.45 rad and 30 % of its distance, so
the two overlap and one look holds both. A flash is a first stroke and one or two weaker flickers 70 to 160 ms apart.
`WeatherRig.LoadWeather` builds one off the `lightning` stream (`Rng.Lightning`) only while `Overlaid.Lightning` is
above 0, so every other sky draws nothing from it. `WeatherRig.TickSkyLight` steps it once a frame and raises
`Flashed` as a flash begins. While it is lit the rig lifts the plain fog colour, the ground's light
(`csky_gi_ambient_fill` and `csky_vegetation_light` under Enhanced; `csky_world_light`, `csky_sun_light` and
`csky_sun_ambient_rgb` under Original) and the new `csky_flash` global, which the volumetric clouds
(`csky_pc_flash_glow`) and the biome dome read; a zero `csky_flash` leaves both as they were. The bolt is A18's and
nothing is damaged. The limits are `Lightning`'s constants: light at most `PeakCap` (1), a stroke's rise over
`RiseSeconds` (0.05 s, three frames at 60 a second) and at most `MaxStrokes` (3) strokes a flash. With Reduce
Flashing on, a strike is one flash, strikes come at half the rate, and `MinGapSeconds` (2 s) stands between them, so no
second holds more than three strokes; with it off a strike of three flashes can hold nine. At full light beside the eye the fog colour
rises by 0.3 of the flash's colour (linear), the Enhanced ground by 0.7 times its albedo, and the Original world
light by 0.36, never past fullbright. A night zone's fog stays under the shaders' night cut through a flash.

Two look proposals sit behind record keys. The fog under a deck: `fog_grey` and `fog_dim` on heavy (0.6, 0.85),
rain (0.75, 0.7) and storm (0.9, 0.5) grey and dim every zone's fog colour and the zenith (`Overlay.Clouded`). A day
colour is dimmed no lower than a luminance of 0.35 (`DayFloor`) and no colour gets brighter, so no zone moves between
day and night. The sky's own colours stay on `ZoneWeather.ClearFog` and `ClearZenith`, and an eye climbing through
the lowest two fifths of the layer (`DeckClimb`) gets them back, with the dome's sun, moon and stars. Deleting the
two keys from the three records rejects it. The rain's light: `rain_light` 0.5 on rain and storm colours a laid
rain's streaks by the view's fog colour times that factor (`Precipitation.CodeFor`'s `fogLit` text), C2B's contrast
(`COLOR` 128 against its 0.69 fog, in linear light), so they stand darker than the fog and lift in a flash; at night the factor is `Overlay.NightRainLight` (2.2), a little lighter than the sky; a mission's own block draws the unlit text. Deleting the key from the two records rejects it.
A kind's rain keeps the original's fall, as C2B's does. A sandstorm's grit lies along its motion past the eye
(`Precipitation.Follow`), stretched by that speed over the fall's up to `MaxStretch` (3), so a plane's speed and turns show in it.

Tests: `LightningTests`; `WeatherOverlayTests.ADimmingKindNeverMovesNight`, `RainIsTheOriginalBlockScaledUnderTheLayer`,
`OnlyAStormFlashesAndOnlyLaidRainIsLit`, `AFogKeyOutOfRangeFails`; the engine suites `weather-lightning` and
`xr-sprite-facing`.

**Verified.** The complete battery on the merged tree at `2da4c865a` passes: 11432 unit tests, 616 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run. The complete battery on the tree at `bd59defa2`, with the later fix to this item, passes as well: 11448 unit tests, 618 in-engine suites with engine errors clean, and 13 goldens hash-identical.

**Original approach (kept for reference).**

**Goal.** A storm reads as a storm and not as more rain: the darkest cloud, heavier rain, stronger
wind on smoke, and the sky and the cloud lit by flashes at irregular intervals.

**Evidence (confidence: lead-only).** `VolumetricClouds.cs` line 61 already holds a `StormPreset`
tune and line 1238 picks it from a `Storm` flag. No lightning or thunder exists anywhere in
`CSVM/src` (a search for both words finds only a plane name table). The world wind is authored per
weather file in the `WIND` block and moves smoke, not aircraft (`CSVM/src/Effects/WorldWind.cs`).
Settled: `VolumetricClouds.Storm` is `Picked == CloudLook.Storm`, and `Picked` is `WeatherState.CloudLookOver`: the
storm kind where a kind is laid, else the mission's own precipitation.
From A2: the storm kind already picks `StormPreset` through `WeatherState.CloudLookOver`, over a closed deck at the record's `deck`
times the preset's `deck_k`, and with no kind laid the mission's own precipitation still picks it. That look is untuned
(`islands-day-storm-*.png` among A2's captures); `StormPreset` and the record's `deck` are A4's to tune.
Wiring contract (A1): strikes a minute are `WeatherState.Overlaid.Lightning`; the wind factor is already in
`WindStatic` and `WindRandomMaxSpeed` before `LoadWeather` builds the `WorldWind`. A darker storm must not darken a
day zone's fog colour below the night tests (`ADimmingKindNeverMovesNight`).

Read from A3: the storm's rain is `Overlaid.Rain` 1.0, which `ApplyOverlay` turns into the original's
full rain field (100 `PARTICLES`); a heavier fall is a larger amount or a scaled `WIND_VEL` in `OriginalRain`.

**Approach.** The storm record selects `StormPreset`, a heavier rain block and a stronger `WIND`.
Add a flash: a short rise in the sky's and the cloud's light on a seeded timer. The flash publishes
its time so B9 can delay the thunder after it. No bolt is drawn and nothing is damaged.

**Model recommendation.** Fable.

**Verify.** `LightningTests` pins a seed's flash times and the rate; `weather-lightning` pins a rewound stream's
flashes on the rig and that no other sky draws from the stream. A `--det` storm's first flash begins at 2.14 s. The
goldens-only pass shows the identity, and the captures show a flash by day, at night and from above the deck.

**⚠ Traps.** The flash timer needs its own seeded stream so `--det` reproduces it and goldens hold
still. A storm by day is dark; see A1's night trap. The wind stays on smoke: a force on aircraft is
out of scope.

## A5 ☑ Sandstorm: a low dust layer with blowing grit

**Landed.** The sandstorm record (`CSVM/data/weather_kinds.json`) flies `fog_altitude` 0.7, `dust_sight` 900, `sun` 0.45,
`ambient` 0.95, `wind` 5, `grit` 2.5 and `sun_tint` [1, 0.8, 0.6]. `dust_sight` replaces A1's `dust` flag, and the
record names no `fog_range`: the haze keeps the sky's own range and the dust is a layer of its own.

The layer is `WeatherState.DustLayer`: the zone's `FOG_ALTITUDE` band times `fog_altitude` (plains 490 to 980 m,
desert 420 to 980 m), full below the low height and thinning to nothing at the high one, with 95 % of the light gone
over `dust_sight` metres of full dust. Its top is the zone's `FogHigh`, which `WeatherCeiling` returns, so C14's
ceiling and the dust's top are one value. `WeatherRig.WriteDust` hands it to the shaders as `csky_dust`, and
`csky_haze_amount` (`CSVM/shaders/csky_atmosphere.gdshaderinc`) lays the dust a sight line crosses over the zone's
haze, with the valley mist's own height sum (`csky_mist_mean`). An eye inside sees a short way, and an eye over the
top sees a tan floor. The biome dome is veiled by the dust along each ray, its sun dimming green and blue first, so
from the ground the sun is a dim orange disc; the volumetric clouds and their shafts take the same veil. Over the
layer the sky and the clouds wear the sky's own fog colour (`csky_dust_clear`, `csky_sky_fog_color_at`), and the
floor's far edge feathers up into the sky across about 5 degrees (`CSKY_DUST_FEATHER`) in place of a ruled horizon.

The grit is a second precipitation field (`WeatherState.Grit`, `PrecipKind.Grit`) on the rain's streak path:
`PARTICLES` = 100 x the amount, 10000 streaks at 2.5 (`Precipitation.MaxCount`), each 0.09 m by 1.5 m in a 36 m
box, drifting at 25 m/s along +z (`WIND_VEL` 5 times the record's `wind`) and sinking 1.5 m/s. Each takes the view's
fog colour, the dust's, at its own shade from 0.55 to 1.6, at an opacity of 0.4, so it dims at night with the fog.
The field fades out through the layer's band and draws nothing above its top.

The record's dimmed and tinted sun is the light inside the layer alone. `WeatherRig.TickDustLight` steps each view's
zone from that light to the sky's own as its eye climbs from the layer's low height to its top
(`WeatherState.Climbed`, in 32 steps), and the first view's step re-applies the scene sun and ambient. The lens flare
takes the sun's share through the dust over the first eye (`WeatherState.SunThroughDust`, to the power 2.6), and the
cloud shadows' darkness takes the share itself (`CloudShadow.SunShare`), so inside the murk no flare draws and the
shadows fade.

A zone's fog under dust is the profile's `sky.dust_colour`. A night zone takes the dust's hue at no more than its own
fog's luminance, in sRGB and in linear (`WeatherState.Dusted`), so it stays under both night tests; dawn and dusk
take the day colour. The sky's own fog colour stays on `ZoneWeather.ClearFog`.

Under Enhanced a night zone's dusted fog takes no sky tint from the zone's lighting tune (`WeatherRig.FogTinted`), so a
night sandstorm is the dust's hue in both graphics modes on every biome, whatever tint the night tune gives its sky. The
farm fences, pens and stock (`GeneratedFences`), which take none of the zone's fog, take the dust along the sight line
(`csky_dusted`), so they fade into the murk with the ground beside them. The engine suites `weather-sandstorm` and
`fog-per-view` pin the two.

Settled against the code: `FOG_ALTITUDE` thins the fog by the fragment's height alone, over a ramp on horizontal
distance, so a short `fog_range` hid every far surface from any height and left the sky clear from the ground. The
precipitation field draws near-level streaks as it stands, since a streak lies along the fall velocity.
`WorldWind` has no prevailing horizontal direction (its static velocity is vertical and its gust walks at random),
so the grit drifts on the block's own `WIND_DIR` 0, as the laid rain slants.

Tests: `WeatherOverlayTests.ASandstormLaysGritInItsDustLayer`, `ADimmingKindNeverMovesNight`, `AFogKeyOutOfRangeFails`;
the engine suites `weather-sandstorm` and `xr-sprite-facing`.

**Verified.** The complete battery on the merged tree at `9f846e704`: 617 in-engine suites pass with engine errors clean, 13 goldens are hash-identical against baseline `ec5062557`, and 11447 unit tests pass with one failure, `PaintPlaneToolTests.AStrokeAcrossTheSeamPaintsACopyOfBothSkinsAndUndoesInOneStep`, which ran for 61 s while other sessions' games held the machine and passes when its class runs alone (14 of 14). The plan changes no paint code. The release tier did not run. The complete battery on the tree at `bd59defa2`, with the later fix to this item, passes as well: 11448 unit tests, 618 in-engine suites with engine errors clean, and 13 goldens hash-identical.

**Original approach (kept for reference).**

**Goal.** On plains and desert a sandstorm fills the air near the ground with sand-coloured murk and
sideways-streaking grit under a dimmed orange sun, and a pilot who climbs comes out into clear air.

**Evidence (confidence: lead-only).** The existing parts are the distance fog's colour, range and
`FOG_ALTITUDE` band (`plains_day_weather.zrd.json`: `FOG_ALTITUDE [700, 1400]`), the precipitation
field with its wind drift (`Precipitation.cs`, `WIND_DIR` and `WIND_VEL` per
`WorldWind.cs`'s header), and the sun's strength and colour. The session read none of the fog or
particle code.
Wiring contract (A1): the dust layer is already on every zone after `LoadWeather`: fog range x`fog_range`,
`FogLow`/`FogHigh` x`fog_altitude` (the layer's top, C14's ceiling, is the zone's `FogHigh`), sun x`sun` tinted by
`sun_tint`, and a day zone's fog colour the profile's `sky.dust_colour`. Grit is `WeatherState.Overlaid.Grit`.

Read from C14: AI sight under a sandstorm is cut below `WeatherState.WeatherCeiling`, which is the highest zone's
`FogHigh` after the overlay; A5 owns that value and changes it there if the dust layer's top is another height.

**Approach.** The sandstorm record sets a short fog range, a low fog altitude band, the biome's dust
colour, a dimmed and warmed sun, a strong `WIND`, and a grit block for the precipitation field. The
dust colour is the one value set per biome, in its profile. No new renderer.

**Model recommendation.** Fable

**Verify.** Captures at ground level, in the layer, under its top, over it and well above, on both biomes at day,
dawn, dusk and night and under both graphics modes.

**⚠ Traps.** The layer's top height is the "inside" ceiling C14 reads, so it must be one named
value. The moving dust wall is #654; do not start it here.

## A6 ☑ Original graphics: the cloud puffs follow the cover

**Landed.** The lead was wrong about the path: there is no puff count to scale. A generated biome draws no cloud card
under Original graphics (its sky is `BiomeSky`'s dome alone, with no fogvol volume and no cloud texture), and a chapter
draws three authored populations (the fogvol card field, the deck tiles and the placed cloud sprites) besides the clouds
painted in its dome. So the cover enters through one new node, `CoverPuffs`
(`CSVM/src/Session/World/CoverPuffs.cs`), which `GameSession.BuildCoverPuffs` builds over a full weathered world only
when the kind is cloudless or has more cover than the sky's own. Light cloud on a biome and "as authored" on a chapter
build nothing, so every authored cloud draws as it did. It works wherever cloud cards draw the sky: Original graphics,
and Enhanced with Volumetric Clouds off. While the volumetric slab stands it is hidden and the slab draws the cover (A2).

- **Clear.** `Follow` hides the deck, the cloud field and the placed cloud sprites and holds the zone
  (`WeatherRig.HideDeck`, `HoldZone`), as the slab does under clear: crossing the band switches no zone and whites
  nothing out. A biome shows its dome, as it does under light. A chapter keeps every cloud painted in its dome: C1 shows
  its upper zone's dawn sky with the painted cloud bank, C3 its painted bank and its three dome clouds.
- **Medium.** A share of 0.21 of a lattice of world cells holds a puff (`Share`: 0.14 a cover step over the sky's own),
  at the fog's own brightness under a paler crown.
- **Heavy, rain and storm.** Every cell holds a puff (`Share` is 1 under a kind's deck), each at least 1.7 cells wide so
  neighbours close the sky, and `Shade` darkens the bases under the fog colour: 0.63 on heavy and rain, 0.57 on a storm.
  The fog colour is A4's greyed and dimmed one, so rain is darker than heavy and the storm is the darkest.

The cards are the remake's far puff pool (`CloudPuffs.Far`) on camera-facing quads at the layer the volumetric clouds
take (`VolumetricClouds.LayerOf`, and the shared `FittedLayer` and `PlacedClouds` lifted out of it), 0.8 of the layer's
depth wide. The lattice is 40 by 40 cells of 500 m wrapped round each view's eye in the vertex stage, and a ring of 40
by 40 cells of 1500 m stands past it, its cards three times as wide and half as tall. A cell holds a puff while its own
hash is under the share, so no puff pops as the eye moves and more cover only adds puffs. A card past the camera's far
plane draws on a shell inside it at the size it subtends, so the original's short clip still closes the sky down to the
horizon. A puff's light is the view's fog colour: it greys under a deck, darkens at night, lifts in a flash and clears
through `DeckClimb` with no code of its own. Under a biome's dome it adds the dome's glow round a flash (`csky_flash`), so
the cloud in front of the dome lights toward the bolt as the dome did. A18's bolt draws over the puffs: on islands the
first seeded flash shows its bolt from the cloud base to the ground. From over the layer a puff shows its pale crown
alone, and where the mission's own deck or cloud field draws the cloud tops (C1) the puffs fade out as the eye climbs
through its band.
Under the layer the cards are the world's backdrop, drawn straight after a biome's dome. From over its floor they sort
among the blended surfaces, over the ground's and under the eye's own plane.

What closes the sky under a deck is the full lattice with its far ring, and the greyed dome behind it (A4's zenith on a
biome, the painted dome below on a chapter). No ceiling card was added. The sun's flare drew through the closed sky, so
both flare rigs now hide it from an eye under a kind's deck (`LensFlareRig.UnderDeck`) and show it again over the climb.
A chapter with no cloud layer (no placed cloud under its band: C3, C5) gets no puff, as it gets no volumetric layer, and
its greyed dome alone is the overcast.

**The painted dome under a deck.** Under heavy, rain and storm a chapter's fog took `Clouded` while its painted dome kept
its colours, so far ground stood as a dark slab against the sky in both graphics modes. `SkyStage.BuildDomes` builds each
dome under such a kind with `SceneBuilder.SurfaceTint.SkyDecked`, whose text (`DeckSkyLines`) greys a texel by `fog_grey`
and dims it by the factor `Clouded` puts on the flown zone's fog (`Overlay.SkyDim`, written to the `csky_deck_sky`
global; the C# twin is `Overlay.CloudedSky`). A texel painted in the fog's colour lands on the fog's clouded colour, so
the horizon band and the fog meet without an edge. No texel gets brighter, so a night dome stays night and a day dome
is dimmed no further than its fog. The grey goes on under Enhanced's sky tint, as the fog's does. A lightning flash
lifts the tinted texel (`DeckFlashLines`) by the lift `WeatherRig.TickSkyLight` puts on the fog, its night ceiling
included, so the band stays level with the fog through a flash. An eye climbing out through `DeckClimb` gets the painted
dome back. Under no kind, clear or medium the dome is built with the text it always had. The dome reads the two keys of A4's fog proposal, so
deleting `fog_grey` and `fog_dim` from the heavy, rain and storm records rejects both. A biome's horizon shows no such
slab: its dome's horizon already wears the fog colour.

Enhanced with Volumetric Clouds off shows what Original shows. Clear hides a chapter's authored clouds, which stayed
before. Medium adds the scattered puffs over the flat shadow pattern's raised coverage. Heavy, rain and storm draw the
full layer, where a biome's sky was the greyed dome alone.

Limits. The dome's dim is the flown zone's, so a chapter whose other zone has a darker fog shows an edge there under a
storm. A dome's sun, moon and star cards grey and dim with it and are not hidden: C5's stars show at half brightness
under a storm. A `FOG_STATE` colour written mid-flight does not move the dome. One camera's height decides the puffs'
draw order for every pane, and from over the layer a far blended surface above it draws under the puffs. An eye
inside the layer on a biome sees a lane of open horizon at its own height between the near puffs.

Tests: `WeatherCloudCoverTests.ThePuffsFollowTheCover` and `APaintedSkyGreysWithItsFog`; the engine suite
`weather-cloud-layer` flies each kind over the islands sky and checks the field, its share and shade, the hidden deck,
which graphics states draw the field, and that the flare hides under a deck alone.

**Verified.** The complete battery on the merged tree at `9f846e704`: 617 in-engine suites pass with engine errors clean, 13 goldens are hash-identical against baseline `ec5062557`, and 11447 unit tests pass with one failure, `PaintPlaneToolTests.AStrokeAcrossTheSeamPaintsACopyOfBothSkinsAndUndoesInOneStep`, which ran for 61 s while other sessions' games held the machine and passes when its class runs alone (14 of 14). The plan changes no paint code. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** Under Original graphics the original's cloud puffs thin out to none at clear and thicken
and darken through medium and heavy, so the four cover steps are visible in both graphics modes.

**Evidence (confidence: lead-only).** Under Original graphics the slab is hidden and the faithful
cloud path draws (`VolumetricClouds.cs` lines 308 to 322). The session read nothing of that path.
Settled: the faithful path has no puff count that a factor could enter. A biome draws no cloud card and a chapter's
three populations are authored placements, so the cover is a node of its own (see Landed).
From A2: the cover to mirror is `Overlaid.Cover` (steps over the sky's own: 0, 1, 2.5, 3.5) and `Overlaid.Deck` (2 on heavy and
rain, 2.5 on a storm), read through `WeatherState.Cloudless` and `CloudLookOver`. With Volumetric Clouds off, Enhanced already
draws the flat shadow pattern at medium's raised coverage and none under a kind's deck, so the puffs should match those.
Read from A4: under Original graphics a storm already flies its greyed fog, its light, its rain and its flashes. A flash
lifts `csky_world_light`, `csky_sun_light` and `csky_sun_ambient_rgb`, so the lit puff cards brighten with it and need no
flash code. A biome's dome greys its zenith and veils its sun, moon and stars under a deck; the puffs' count and tint stay A6's.

**Approach.** Scale the puff count and tint by the weather record's cover. Light, and a chapter's
"as authored", leave the puffs exactly as the original draws them.

**Model recommendation.** Fable.

**Verify.** `weather-cloud-layer` and the unit tests pin the identity at light and "as authored", the steps and the
clear case. The goldens-only pass shows no hash moves with no weather named. Contact sheets of islands and appalachia
by kind, from below and above with the Enhanced frame beside each, and of C1, C3 and C5 before and after, show the looks.

**⚠ Traps.** The faithful path reproduces the original. Any change must be the identity when no
weather is named, or it is a fidelity regression on every chapter. A chapter's painted dome cannot
change cover; say in the item's landing record what clear looks like there.

## A7 ☑ Chapters take the overlay on their authored weather

**Landed.** A chapter flies every chapter kind over every zone it authors through `WeatherRig.LoadWeather`, as A1 left it; A7
settles the five open rules.
- **`FOG_STATE` events.** `WeatherState.Overlay.Over` (`CSVM/src/Effects/Weather.cs`) lays a kind's fog range and altitude
  factors and `Clouded` on the fields an event carries, and `WeatherRig.ApplyFogState` applies it before writing, so a mission
  script that writes fog mid-flight keeps the weather. `Clouded` never moves a colour across either night test, so a written
  day fog stays day and a night one night. No dust is laid on an event, since no chapter flies a sandstorm.
- **The whiteout band.** The mission's `CLOUD_COVER` band stays where it was authored; no kind adds a second band or moves it.
  A chapter with no `CLOUD_COVER` band gets no whiteout under any kind, and its kind's rain falls ungated (A3).
- **Authored precipitation.** A mission that rains or snows keeps its own block and band under every kind: one field, never
  two. A storm over it leaves the authored field as it is (no stronger fall); the storm's light, fog, wind and flashes still lay.
- **The sight ceiling.** `WeatherState.WeatherCeiling` under rain or a storm is the top of `PrecipBand`, the laid band or the
  mission's own `CLOUD_COVER` band over its own rain or snow, so a wet chapter cuts sight like a wet biome. Where no band stops
  the fall it is infinite: the rain reaches every height, so every watcher is inside it. `RainCeiling` is unchanged.
- **Night.** No kind moves a chapter zone between day and night (`ChapterWeatherTests`, below).
The campaign ignoring `--weather=` and a sandstorm named on a chapter being reported and not flown were already pinned by
`WeatherOverlayTests` (`Fly("--campaign=probe:3", "--weather=storm")`, `Fly("--chapter=C4", "--weather=sandstorm")`).
Tests: `CSVM.Tests/ChapterWeatherTests.cs` (`EveryChapterMission_KeepsItsNightAndItsOnePrecipitationField`, one theory per
chapter kind over every shipped chapter mission's `weather.json` through `CSVM_DATA_ROOT`, checking both night tests per zone,
the band unmoved, an authored block kept and the ceiling; `AStormOverAMissionsOwnRain_CutsSightToItsBand`;
`AFogState_TakesTheKindsFactors_AndKeepsDayOrNight`), and the `fog-state` suite's storm case. Docs: the `Effects` and `Session`
architecture entries, `docs/career-mode.md`.

**Verified.** The complete battery on the merged tree at `9f846e704`: 617 in-engine suites pass with engine errors clean, 13 goldens are hash-identical against baseline `ec5062557`, and 11447 unit tests pass with one failure, `PaintPlaneToolTests.AStrokeAcrossTheSeamPaintsACopyOfBothSkinsAndUndoesInOneStep`, which ran for 61 s while other sessions' games held the machine and passes when its class runs alone (14 of 14). The plan changes no paint code. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** A chapter map outside the campaign flies clear, medium, heavy, rain or storm when one is
named, on top of the mission's authored weather, and flies as authored when none is. The campaign
ignores weather. A sandstorm named on a chapter is reported and not flown.

**Evidence (confidence: lead-only).** A chapter's weather is authored per mission and per zone
(`WeatherState` in `CSVM/src/Effects/Weather.cs`: zone names are per chapter), with a cloud band
whiteout a biome's `CLOUD_LAYER` does not have. Chapter missions already author fog, rain and night
(`CSVM/data/career_weather.json`: C4 "fog" and "rain, fog"; C1B and C5 are night). The session did
not read how a chapter's weather is loaded for a scenario or a career job.
Settled: a chapter's `weather.json` loads through `WeatherRig.LoadWeather` (`SkyStage`'s else branch, or the folder `MissionSpec.WeatherMission` names on a career job), and the whiteout band is `WeatherState.CloudBottom`/`CloudTop`/`CloudThickness` from `CLOUD_COVER`, built in `SetupWhiteoutAndPrecip`.
Wiring contract (A1): a chapter's weather.json (or a career job's rolled mission's) also loads through
`WeatherRig.LoadWeather` (`SkyStage`'s else branch), so `--weather=` on a chapter already lays the overlay on every
authored zone there; `WorldSpec.WeatherKinds` already refuses a sandstorm and the campaign. Still A7's: the whiteout
band, `FOG_STATE` events writing fog over the overlay, and a mission that already rains.
Read from A4: `Overlay.Clouded` greys and dims every authored zone's fog colour under heavy, rain and storm on a chapter
too, and never moves a zone between day and night. `DeckClimb` takes the `CLOUD_COVER` band where no `CLOUD_LAYER` is named,
so above two fifths of the band the eye gets the zone's authored fog colour back. A flash and that climb write the plain
globals only: panes in disagreeing zones take neither, a `FOG_STATE` colour stops the climb, and a chapter's painted dome
reads no flash. A mission's own rain keeps `StormPreset` and its unlit streaks.

Read from C14: a chapter overlay cuts AI sight only on a career sortie and only where `WeatherState.WeatherCeiling` is
not null, so rain or a storm over a mission authoring its own precipitation (`RainLaid` false) cuts nothing; A7
decides whether that ceiling should be the authored `CLOUD_COVER` band's top.

Read from A3: an overlay with rain on a mission that authors its own precipitation keeps the authored block and
band (`RainLaid` false), so no second field is built; a dry chapter under rain gets the synthesised block gated by
its `CLOUD_COVER` band, or ungated where the chapter has none.

Read from A6: under heavy, rain and storm a chapter's painted dome greys and dims with the flown zone's fog
(`SurfaceTint.SkyDecked`) and lifts with it in a flash, and under clear the zone is held wherever cloud cards draw, so the
band whites nothing out there.

**Approach.** Apply the same record to a chapter's `WeatherState`, on every zone it authors. The
factors multiply the authored fog and light, so rain on a fog mission thickens it. "As authored" is
the identity and is the default. The campaign's launch path never sets a kind.

**Model recommendation.** Opus.

**Verify.** The ground rules' 8-chapter `--freecam` regression with no weather named, unchanged.
Settled: C1 (`ZONE1` below its deck, `ZONE2` above) under authored, heavy, rain and storm by both graphics modes, plus C5 and C4/M05 (see Landed).

**⚠ Traps.** A mission that already rains must not get two precipitation fields. A night chapter
stays night under every overlay.

## A18 ☑ Visible lightning bolts

**Landed.** A flash within sight hangs one bolt under the world root (`WeatherRig.ShowBolt`, node `lightning_bolt`)
from where the flash stands in the cloud, 120 m over the deck's floor (`WeatherState.DeckClimb`, a biome's layer or
a chapter's `CLOUD_COVER` band), down to the surface under it, so the flashes of one strike stand as bolts side by
side. The surface is a generated world's `HeightAt`, never
under its sea (`WeatherRig.GroundAt`, set by `SkyStage`), else the first `CollisionLayers.World` collider under the
flash, else height 0. The bolt stands for the flash's `Duration` and is freed on the frame after it. Nothing is
built, drawn or ticked under a sky with no lightning, and nothing is damaged, pushed or collided with.

The shape is `Lightning.Bolt(flash, drop)` (`CSVM/src/Effects/Lightning.cs`), engine-free: a main channel of 64
pieces by midpoint displacement, 2 to 4 forks leaving it at 0.35 to 0.75 rad from straight down for 0.3 to 0.6 of the
drop left under them, and one finer twig on about half the forks, so 3 to 9 channels. No point strays further aside
than `BoltSpread` (0.75) of the drop. Its seed is the flash's own `Time`, `Bearing` and `Distance` bits, so the
shape draws nothing more from `Rng.Lightning`: A4's flash sequence, the `Flash` record and the distance roll are as
they were, and B9 reads nothing new.

The drawing is `LightningBolt` (`CSVM/src/Effects/LightningBolt.cs`): one mesh of view-facing ribbons under one
additive, unshaded shader in both graphics modes, with no dependence on bloom. A channel is a core 2.4 m wide (never
under 1.5 pixels) with a short skirt, in a blue glow 16 m wide (never under 8 pixels), under a faint halo 90 m wide
along every fourth point. Its light is the flash's stroke curve (`Lightning.Intensity`), so it flickers with the
ground and the cloud, and the forks decay over `BoltForkSeconds` (0.09 s): a flicker relights the main channel
alone. It fades over 120 m into the cloud at its top, and for an eye climbing through `DeckClimb`, so from over the
deck no bolt shows and the cloud's own glow carries the flash. Under Enhanced the volumetric clouds dim it as they
dim the puffers (`csky_pc_veil_at`), and it draws over the cloud slab at the puffers' priority.

The fog rule: a flash draws a bolt while its `Distance` is under 1.5 times the far fog distance of the primary view's
zone (`LightningBolt.SightScale`), and the bolt fades linearly from the fog's near distance out to that limit. A flash
past it stays sheet lightning in the cloud. A bolt under 100 m long draws none. With the roll uniform over 800 to
6000 m, the share of flashes with a bolt under a storm is: islands by day 55 % under Original graphics (fog to
2450 m) and all under Enhanced (4900 m), islands by night 75 % (3150 m), appalachia by day 65 % under Original
(2800 m) and all under Enhanced. On chapter C1 under Original graphics a storm's fog ends at 612 m, so 2 % draw a
bolt; under Enhanced there a flash 3448 m off drew one.

Measured at the first flash's peak on islands, 1880 m off, same eye and frame with and without the bolt (Rec. 709
luma of the frame's bytes, 0 to 255): Enhanced day mean 92.4 to 93.1 and brightest pixel 164 to 236; Enhanced night
62.3 to 63.1 and 114 to 231; Original day 154.1 to 154.6 and 206 to 255; Original night 103.6 to 104.4 and 156 to
255. The frames before the flash are pixel-equal with and without. Under Enhanced the default temporal anti-aliasing
holds a line this thin under full white, and it rings dark beside a core that ends within a pixel, which the skirt is
for. Captures: `.scratch/plan-weather/A18/sheets/`. Stills cannot show the flicker's rhythm, the bolt against a moving
view, or how it sits with thunder.

**Verified.** The complete battery on the merged tree at `9f846e704`: 617 in-engine suites pass with engine errors clean, 13 goldens are hash-identical against baseline `ec5062557`, and 11447 unit tests pass with one failure, `PaintPlaneToolTests.AStrokeAcrossTheSeamPaintsACopyOfBothSkinsAndUndoesInOneStep`, which ran for 61 s while other sessions' games held the machine and passes when its class runs alone (14 of 14). The plan changes no paint code. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** Each lightning flash shows a bolt: a bright, branching line between the storm deck and the
ground or the sea, at the flash's bearing and distance, for the length of its strokes. It damages
nothing.

**Evidence (confidence: lead-only).** A4's flash already carries where it is: `Lightning.Flash` holds
`Time`, `Strength`, `Bearing`, `Distance` and `Duration` (`CSVM/src/Effects/Lightning.cs`), raised
once per flash by `WeatherRig.Flashed`, and the shader global `csky_flash` drives the cloud glow and
the dome's flash lobe. Nothing draws a bolt. Read for this item: `Lightning.Strike` rolls a flash's distance and
bearing and nothing else of its shape; `WeatherRig.TickSkyLight` places the flash from the first player's eye at
120 m over the deck's floor and writes `csky_flash` (place and light); the clouds' `csky_pc_flash_glow` and the
dome's lobe read that global and need nothing from a bolt.

**Approach.** Draw one bolt per flash where the flash says it is, from the deck's underside to the
surface, shaped from the flash's own seeded stream so a deterministic run reproduces it, and lit by
the flash's stroke curve so it flickers with the light. Both graphics modes, day and night. Publish
nothing new: thunder still reads `WeatherRig.Flashed`.

**Model recommendation.** Fable.

**Verify.** `--det` captures of a bolt at its peak by day, dusk and night from below the deck at 1880 m and
3448 m on islands and appalachia, one flash frame by frame, from above the deck, under Original graphics, and flown
on a chapter, in the cockpit, in two panes and in the stand-in headset; the frame's mean and brightest pixel with
and without the bolt; goldens unchanged with no storm flying.

**⚠ Traps.** The bolt's shape must draw from the lightning stream alone, and nothing may be drawn
or built when no storm flies. A bolt is the brightest thing on screen: keep it a thin line with a
soft glow and keep A4's cap on the frame's brightness. Lightning damage stays out of scope.

# Wave B, sound

## B8 ☑ CC0 rain, wind and thunder candidates, picked by ear

**Landed.** The user picked by ear from five rain, five wind and ten thunder candidates, all from freesound.org, each
sound's own page stating Creative Commons 0: the rain loop "Rain Indoor Cabin (loop)" (PhilllChabbb 232731), the wind loop
"Polar Wind" (Fission9 521820) and one thunder clap, "Heavy Thunder Strike, no Rain" (BlueDelta 446753). They ship as
`CSVM/data/sounds/weather_rain`, `weather_wind` and `weather_thunder` (`.mp3.bin`, 3.2 MB together), each credited in
`CSVM/data/sounds/credits.txt` with its page, licence and SHA-256. The shipped bytes are freesound's 128 kbps preview
MP3s, unedited; a sound's original needs a freesound login, so an original is a later file swap. The picked rain loop is
a quiet recording, so `WeatherSound.RainGain` is 4 (see B9). The candidates not picked stay in
`Z:\CSVM\tmp\weather-sounds\` (git-ignored) with `CANDIDATES.md`.

**Verified.** Each pick's freesound page states Creative Commons 0 (read when the candidates were gathered), and each shipped
file's SHA-256 equals its preview's in the candidates folder. Recorded off screen through `RunProbe.ps1` with
`--write-movie` at `--volume=1.0`, `--det` freecam: rain on islands at 300 m holds -45.2 dBFS with no level dip and no
sample jump above the recording's own spread at either wrap of its 16.3 s loop; a plains sandstorm at 150 m holds about
-38 dBFS with no dip at the wind loop's 61.6 s wrap and one small sample jump there (13 times the local median, the
largest elsewhere 12); a storm's clap due at 9.75 s lands its strike at 9.80 s, the file's 1.1 s of quiet before the
strike skipped (`WeatherAudio.ThunderLeadS`). Before the gain change the rain loop played at -63 dBFS, 25 dB under the
wind. The complete battery on that tree passes: 11449 unit tests, 618 in-engine suites with engine errors clean, and 13
goldens hash-identical against baseline `ec5062557`; the release tier did not run. It took 828.1 s beside another
session's battery, so it gives no reading against the 300 s landing limit. Nobody has listened to the picks in flight.

**Original approach (kept for reference).**

**Goal.** The user has picked one rain loop, one wind loop and a few thunder claps, all CC0, and the
files and their sources are recorded.

**Evidence (confidence: lead-only).** No rain or thunder sound exists in the game:
`Precipitation.cs` references no audio and no file under `CSVM/src` mentions thunder. Shipped sounds
are CC0 only, never CC BY (the user's standing rule for the explosion pack).

**Approach.** Search for CC0 candidates, a few per sound. Hand them to the user to audition, and
keep the picks. Record each pick's source and licence in `CSVM/data/sounds/credits.txt`.

**Model recommendation.** <TODO: not settled in the session>

**Verify.** The user's pick by ear. Each file's licence page read and its CC0 statement confirmed.

**⚠ Traps.** A sound whose page says CC BY or "free for personal use" is out, whatever it sounds
like. The loops must loop without a seam.

## B9 ☑ The rain loop, the wind loop and thunder after each flash

**Landed.** `WeatherAudio` (`CSVM/src/Session/World/WeatherAudio.cs`) plays the flown kind's sound, non-positional on
the Effects bus, through `FlightAudio.UpdateLoop` and `PlayOneShot` (now internal): a rain loop while the kind's rain
falls, a wind loop under a strong wind and a thunder clap under lightning. `GameSession.BuildWeatherAudio` builds
it over a full world, never under `--mute`, and ticks it after the weather rig at the first player's eye height.
`Create` returns null for a kind with none of them, so no kind, clear, light, medium and heavy build no node and no
player. The sounds are shipped MP3s, `CSVM/data/sounds/weather_rain`, `weather_wind` and `weather_thunder`
(`.mp3.bin`), credited in `credits.txt` and loaded by `WorldSounds.Shipped`, which sets the MP3's loop flag for the two
loops; `AddShipped` loads through it too. They are the user's picks (B8).

The levels and timing are `CSVM/src/Effects/WeatherSound.cs`, engine-free, every value a TUNE constant. The rain loop
plays at `RainGain` (32, far over 1 because the picked loop is a quiet recording) times the root of the record's `rain`
over `RainFull` (2, a storm's): a storm 32, rain 17.5.
It fades out through `WeatherState.PrecipBand`, the band the rain field itself fades through, so it is silent over the
rain's ceiling. The wind loop plays by the record's `wind` between `WindQuiet` (2, rain's, silent) and `WindFull` (5, a
sandstorm's), up to `WindGain` (3): a storm 2, a sandstorm 3. A clap's `ThunderGain` is 3. The three gains are set
against a cockpit's engine, which measured -15 dBFS. `WorldWind` has no height term (its gust is
horizontal and the same everywhere), so a storm's wind plays at every height. A sandstorm's falls by
`smoothstep(Bottom, Top, eye height)` of its `DustLayer` to `DustFloor` (0.2) over the top. A strike sounds one clap, its first flash's, and up to four ring at once. It is due at the flash's
`Time` plus its `Distance` over 343 m/s, clamped to 1 to 18 s, at the flash's `Strength` times the root of `NearM` over
its distance (a line source). It plays once `WeatherRig.Lightning.Time`, the sim's clock, passes that time, so a paused
sortie claps nothing. One clap ships; `ClapPick` chooses among several from the flash's own `Time` and `Distance` bits, so
nothing is drawn from `Rng.Lightning` or any other stream.

Limits: one mix per machine at the first player's eye, so a second pane hears the first player's height. A chapter
mission's own rain with no kind laid is not heard, since only a kind's record sounds. The wind loop's seam and the
clap's tail are the previews' own, uncut. Tests: the engine suite `weather-sound` (`CSVM/src/Testing/WeatherSoundSuites.cs`).

Measured with the files shipped before the pick (B8 holds the picked files' readings) and a `lightning` of 4: a `--det` freecam storm on islands at 300 m, recorded through `RunProbe.ps1` with `--write-movie` at
`--volume=1.0`, holds the loops from the first second (about -45 to -35 dBFS) where the same recording with no kind is
digital silence for all 25 s. The first flash at 4.27 s, 1880 m off, logs its clap at 9.75 s (4.27 + 1880 / 343), and the
recording's level jumps 14 dB at 10.0 to 10.1 s. A rise at 4.4 s is the wind recording's own gust: a sandstorm, which has no
lightning, shows it at the same time. The recordings, their level readouts and the script are in
`.scratch/plan-weather/B9/`. Nobody has listened to them.

Owed to the user: whether the rain and the sandstorm's wind should fade above the weather as built (rain silent over the
band's top, the dust's wind to a fifth), whether the loop seams are heard in flight, and whether the levels sit in the
mix.

**Verified.** The complete battery on the merged tree at `4c19ebcef`, with every item of the plan landed, passes: 11448 unit tests, 618 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run. The run took 518.0 s while other programs held memory, so it gives no reading against the 300 s landing limit.

**Original approach (kept for reference).**

**Goal.** Rain is heard while it falls, wind is heard in a storm and a sandstorm, and each lightning
flash is followed by a thunder clap after a delay.

**Evidence (confidence: lead-only).** A4 publishes the flash times. The own-plane loops are
non-positional `AudioStreamPlayer`s on the Effects bus, built by `FlightAudio.MakeLoop` and driven
each frame by `UpdateLoop` (`CSVM/src/Flight/Audio/FlightAudio.cs`). The one shipped sound loads
through `WorldSounds.AddShipped` (`CSVM/src/Mech3/WorldSounds.cs` line 186), which wraps the bytes
in an `AudioStreamMP3` with no loop flag and takes MP3 only. The sound-pack path reads WAV and Ogg,
and its WAV parser refuses more than two channels. So a shipped loop needs either the MP3's loop
flag set or a shipped Ogg path, and a four-channel or FLAC original is converted before it ships.

Read from A3: rain falls when `WeatherState.Precip` is set; the overlay's own rain has `RainLaid` and stops at
`RainCeiling`, the metres above which a pilot is out of the rain.

Read from A4: thunder reads `WeatherRig.Flashed`, an `Action<Lightning.Flash>` event on the session's rig
(`GameSession.Weather`) raised once as each flash begins. The flash carries `Time` (seconds on `WeatherRig.Lightning.Time`'s
clock, which steps with the sim), `Strength` (0.55 to 1), `Distance` (800 to 6000 m from the first player's eye), `Bearing`
and `Duration`; `WeatherRig.Lightning.Last` holds the same record. `WeatherRig.Lightning` is null under every kind but a
storm. A delay drawn for the clap comes off B9's own stream, never `Rng.Lightning`, or the flash times move.

Read from A5: a sandstorm's dust is `WeatherState.DustLayer` (`Bottom`, `Top`, `Sight`), null under every other kind, and
its record's `wind` is 5. The air is full dust below `Bottom`, thins to `Top` and is the sky's own above it, where the
grit stops too. The wind loop is loudest below `Bottom` and should fall with `1 - smoothstep(Bottom, Top, eye height)`,
the share `WeatherRig.TickDustLight` lights each view by, to a quiet level above the top.

**Approach.** Play the rain and wind loops while their kind flies, at a level set by the record.
Schedule a clap after each flash with a seeded delay. The thunder is not positional.

**Model recommendation.** Opus.

**Verify.** A `--write-movie` recording at `--volume=1.0` of a `--det` storm, its level read over time for the loops
and a clap after the first flash, against the same recording with no kind; the engine suite `weather-sound`.

**⚠ Traps.** Whether the loops fade above the weather's ceiling was not decided; B9 builds the fades and the
question is owed to the user (see Landed).

# Wave C, career

## C10 ☑ Biome contracts roll a weather on their seed

**Landed.** `ContractModifiers.OverlayOf` (`CSVM/src/Session/Career/ContractModifiers.cs`) rolls a biome contract's kind on
the `"modifiers"` stream at draw 1002 (`OverlayDraw`, after the time's 1000 and the sky's 1001), walking the profile's
`sky.weather` weights in file order; a list weighing nothing gives light cloud. `Roll` carries it as `Overlay` wherever it
rolls a sky: a sortie over a biome with skies of its own, and an air race. A chapter contract, a unique or scenario contract
and a pilot duel or mutiny carry none. `CareerSorties.SortieOf` writes its name to the new `CareerSortieSpec.Weather`
(`CSVM/src/Spec/SessionSpec.cs`) and a race's to the new `WorldSpec.RaceWeather` through `WithCareerRace`;
`WorldSpec.Weather` (`CSVM/src/Spec/WorldSpec.cs`) flies `--weather=` first, then that rolled name, then the default.
`CareerDirector` sets `ContractModifiers.OverlayOverridden` when the kind flown is not the rolled one, and logs the kind
beside the sky. Saves: modifiers are re-derived from the seed on every page and in the session (`CareerState` line 414
and `SortieOf` call `Roll`), and nothing about the sky is saved, so the kind needs no save field (decision 20). Co-op:
the host sends the rolled sky's name in the word's `sky` key (`CareerCoop.Write`); the kind is not sent, and
`CareerCoop.Read` rolls it again from the received seed and stage with `OverlayOf(CareerSortieSpec)`, so the wire format is
unchanged (decision 21). A host's `--weather=` does not reach the guest, exactly as its `--sky=` does not. Tests:
`CSVM.Tests/CareerWeatherRollTests.cs` pins every other modifier of 300 seeds of five jobs on every biome to a hash
taken from the code before the roll was added, checks each biome's shares against its weights within 2 points and that
no unlisted kind rolls, that the solo player and a co-op guest fly the board's kind in a sortie and a race, and that the
flag beats the roll. The `career-weather-flown` suite flies an islands patrol whose contract rolls rain and checks the
spec, the sky's laid kind and the rain.

**Verified.** The complete battery on the merged plan tree, with A2, A3 and C10 together, is green: 11395 unit tests passed, 613 engine suites passed with engine errors clean, and all 13 goldens are hash-identical against baseline `ec5062557`. The release tier did not run. The pinned hash of every other modifier over 300 seeds, 5 jobs and every biome holds, so no existing draw shifted. The agent's own full unit runs failed 2 tests, then 1, then 0 while a sibling's game was running; the battery on a quiet machine shows none.

**Original approach (kept for reference).**

**Goal.** A career contract on a generated biome rolls one of its biome's weather kinds by weight,
on a draw of its own, and the sortie flies it. No contract's time of day changes.

**Evidence (confidence: lead-only).** `ContractModifiers.SkyOf`
(`CSVM/src/Session/Career/ContractModifiers.cs` lines 188 to 214) rolls the time from
`CareerTunes.TimeChances` (`CareerTunes.cs` lines 362 to 367) and then picks among that time's
states on a separate `SkyDraw`. `CareerDirector.cs` line 498 puts the rolled state on the spec. The
rolled weather joins the same record.

**Approach.** Add a `weather` weight list to each biome profile with decision 7's start values. Roll
the kind in `ContractModifiers` on a new named draw, after the time and sky draws, and carry it on
the modifiers record beside `Sky`. `CareerDirector` writes it to the spec. `--weather=` beats the
roll, as `--sky=` beats the rolled sky.

**Model recommendation.** Opus.

**Verify.** `CareerWeatherRollTests.BiomeContracts_KeepEveryOtherModifier` (time, sky and every other modifier pinned
from the unchanged code) and `TheKind_RollsAtTheProfilesWeights_AndNeverAKindTheBiomeLacks`; the existing
`CareerTimeRollTests.ChapterContracts_KeepEveryModifier` still holds.

**⚠ Traps.** The new draw must not shift any existing draw, or every contract's time changes. A
career in progress sees its open contracts gain a weather (decision 20); that is accepted and needs
no migration.

## C11 ☑ Chapter jobs roll the overlay on top of their mission sky

**Landed.** `CSVM/data/career_weather.json` is generated: the release tier's `career-weather` suite
(`CSVM/src/Testing/CareerWeatherSuites.cs`) measures it from the install and writes it with `CareerWeather.Write`. Each world
now holds `kinds`, the chapter weights (clear 35, authored 20, medium 15, heavy 10, rain 13, storm 7, the same for every world,
per world because the file is keyed by world); they are no measurement, so `Write` carries the committed ones into the file it
writes and they are edited in place. The suite also marks `wet`, from the weather files and not the label text, a world whose
`IA1` authors precipitation and a variant that authors precipitation or a nearer fog than `IA1`'s. **Disproof:** the lead that
only C4's "fog" and "rain, fog" skies are wet is wrong. C1C's and C2B's `IA1` rain and C4's snows, so every sky of those three
worlds is wet (their variants' labels say "bright" or "fog" because a label names only what differs from `IA1`), and their
jobs roll no kind; C1, C1B, C2, C3 and C5 roll one. `CareerWeather.Kinds`, `CareerWeather.Wet` and `WeatherVariant.Wet` read
them (`CSVM/src/Session/Career/ContractModifiers.cs`).
`ContractModifiers.Roll` rolls a chapter contract's kind with `OverlayOf(seed, chapter, variant, weather)` on C10's draw 1002,
which no chapter contract drew before, over the mission sky it rolled (`VariantOf`, the old draws 0 and 1); a wet sky rolls none.
A chapter air race rolls one over its world's own sky and, being `Unpaid`, pays no share (decision 22); a pilot duel, a mutiny
and a unique contract roll none. The kind lands on `ContractModifiers.Overlay`, so the board's second label, `OverlayShare` and
the sight cut follow unchanged. `CareerSorties.SortieOf` and `CareerState.CompleteSortie` now roll on `CareerWeather.Shipped`
(the committed file, read once; the test assembly binds the repository's copy) instead of `CareerWeather.None`, since the chapter
kind needs the table. `ContractModifiers.OverlayOf(CareerSortieSpec, chapter)` re-rolls a guest's variant and kind from the
seed and the word's chapter (`CareerCoop.Read`), so the wire is unchanged. Tests (`CSVM.Tests/CareerWeatherRollTests.cs`):
`TheChapterWeights_AreIslandsWithAsAuthored_AndOnlyTheWetWorldsSkiesAreMarked`,
`AChapterJob_RollsItsKind_OverItsMissionSky_AndNoneOverAWetOne` (shares within 2 points over 6000 seeds per world, none over a
wet sky), `AChapterJobsKind_IsFlownByTheSoloPlayerAndACoopGuest_AndNamedAndPaidOnTheBoard` (sortie and race, host and guest
specs equal, every chapter kind flown, "; <variant>; storm" on the board and the storm's share paid);
`CareerTimeRollTests.ChapterContracts_KeepEveryModifier` keeps its hash from before the time roll over 60 seeds of every job on
every world, hashing the fee without the kind (`m with { Overlay = null }`), which proves the mission sky, night, ambush,
bonuses, fee and threat unmoved. `LaPushAndManhattan_StayNight_AtTheirFeeAndThreat` reads the night's fee the same way. The
`career-weather-flown` suite flies a C1 patrol that rolls rain over a dry sky and checks the flown `WorldSpec.Weather`, the
laid rain and `OverlayFlown`.

**Verified.** The complete battery on the merged tree at `9f846e704`: 617 in-engine suites pass with engine errors clean, 13 goldens are hash-identical against baseline `ec5062557`, and 11447 unit tests pass with one failure, `PaintPlaneToolTests.AStrokeAcrossTheSeamPaintsACopyOfBothSkinsAndUndoesInOneStep`, which ran for 61 s while other sessions' games held the machine and passes when its class runs alone (14 of 14). The plan changes no paint code. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** A career job on a chapter map rolls an overlay by its chapter's weights on top of the
mission sky it already rolls. A mission sky that authors fog or rain rolls none.

**Evidence (confidence: lead-only).** `CSVM/data/career_weather.json` lists each chapter's mission
skies with a label ("clear", "bright", "fog", "rain, fog") and a night flag. The session did not
read the code that rolls among them.
Settled: `ContractModifiers.Roll` draws the variant on the `"modifiers"` stream (draw 0 at `CareerTunes.WeatherChance`, draw 1 the pick) from `CareerWeather.Variants`; the `career-weather` suite measures the table.

Read from C10: the rolled kind is `ContractModifiers.Overlay`, null on a chapter contract today; `Roll` sets it from
`OverlayOf` on draw 1002 (`OverlayDraw`), which a chapter roll can reuse. `CareerSortieSpec.Weather` and
`CareerCoop.Read`'s `OverlayOf(CareerSortieSpec)` derive it only for a sortie with a generated stage, so a chapter kind
needs both widened.

Read from C12 and C13: the board and the slip name the overlay through `CareerContractsContent.WeatherLabels`, which
already yields the chapter variant's label first and then `Overlay`'s, so a chapter kind joins as a second label
("clear; storm") with no change there; `Authored` names nothing. The fee pays `WeatherFeeShare` for the variant and
`OverlayShare` for the kind as separate terms, both on the base fee, and `CareerDirector` sets `MissionSpec.OverlayFlown`
from `Overlay` and `OverlayOverridden`, so a chapter kind pays once it is on `Overlay` and the director's override check
compares it with the flown `WorldSpec.Weather`.

**Approach.** Add a weight list per chapter to `career_weather.json`, islands' values with "as
authored" in light's place: clear 35, as authored 20, medium 15, heavy 10, rain 13, storm 7. Mark
the mission skies that author fog or rain so they roll no overlay. Reuse C10's draw.

**Model recommendation.** Opus.

**Verify.** Settled: see Landed.

**⚠ Traps.** `career_weather.json` may be generated from the install.
Settled: it is generated by the `career-weather` suite (`CareerWeather.Write`), which now keeps the committed weights.

## C12 ☑ The board and the briefing name the weather

**Landed.** `CareerContractsContent.WeatherLabels` (`CSVM/src/UI/Menu/Original/CareerContractsContent.cs`) yields a
contract's weather labels in board order: its world's variant label (`ContractModifiers.Weather`), then the rolled kind's
line from `data/text/en/career_contracts.json` (`weather_clear` "clear", `weather_medium` "cloudy", `weather_heavy`
"overcast", `weather_rain` "rain", `weather_storm` "storm", `weather_sandstorm` "sandstorm"). Light cloud, "as authored"
and no kind name nothing, so a chapter, unique or scenario contract prints what it printed before. The board's terms line
prints each label as a "; label" clause before the night, dawn or dusk clause (an islands patrol reads "...; storm; Night"),
and the orders slip (`CareerSortieBriefing.Sections`) lists those naming rain, a storm or a sandstorm (`WeatherThreats`) as a
"Weather: label" threat above the night. A kind the variant's label already says is not repeated ("clear, bright"). The
board reads `ContractModifiers.Roll(...).Overlay`, the value `CareerSorties.SortieOf` hands the sortie, so the label is the
kind flown. Tests: `CareerWeatherRollTests.TheBoardNamesTheKind_TheSortieFlies` finds an islands patrol whose seed rolls a
storm, asserts its board terms carry "; storm" and that `SessionSpec.FromCareer` flies `Storm` for it, and pins the label of
every kind (none for light, authored and null). Captures through `RunProbe.ps1 --menu=career:<pose>` show the labels on
`contracts-waimea` ("rain", "cloudy", "clear"), `contracts-night` ("overcast" beside Dawn); a long terms line already clipped at the page's edge clips one clause sooner.

**Verified.** The complete battery on the merged tree at `2da4c865a` passes: 11432 unit tests, 616 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** The contracts board and the sortie briefing name the rolled weather, and name both the
mission sky and the overlay on a chapter job.

**Evidence (confidence: lead-only).** The board already prints a chapter weather label and a time
clause (`CSVM/src/Ui/Menu/Original/CareerContractsContent.cs` lines 251 to 253), and the briefing
lists time among its threats (`CareerSortieBriefing.cs` lines 570 to 576). New lines go in
`data/text`, and career lines are English only.

Read from C10: the board's kind is `ContractModifiers.Roll(...).Overlay`, the same value the sortie flies
(`CareerSortieSpec.Weather`, `WorldSpec.Weather`), null where no kind is rolled.

**Approach.** Add one text line per kind and print it where the time clause is printed. Light cloud
and "as authored" print nothing.

**Model recommendation.** Opus.

**Verify.** `CareerWeatherRollTests.TheBoardNamesTheKind_TheSortieFlies`: the board's "; storm" for the first islands
patrol seed that rolls a storm, the flown spec's `Storm` for the same contract, and each kind's label.

**⚠ Traps.** No hint lines on career screens: the weather is a label, not a sentence explaining what
it does.

## C13 ☑ Hazard fee shares

**Landed.** `CareerTunes.RainFeeShare` (0.05), `StormFeeShare` (0.10) and `SandstormFeeShare` (0.10)
(`CSVM/src/Session/Career/CareerTunes.cs`) are read by `ContractModifiers.OverlayShare`, which gives none for a cloud
cover, an `Unpaid` contract (an air race, a unique or scenario contract) or an `OverlayOverridden` one.
`ContractModifiers.Fee` adds the base fee times the sum of `WeatherFeeShare` (when the chapter weather or a rolled night
applies) and `OverlayShare`, rounded once, so a stormy night pays 25 % more; `Threat` is unchanged, so no kind adds a
skull. The paid fee follows the board's: `CareerDirector` sets the new `MissionSpec.OverlayFlown` when the contract rolled
a kind and no flag overrode it, carries it to the new `SortieResult.OverlayFlown`, and `CareerState.CompleteSortie` adds
`OverlayShare` to the night's share on the same base. `WeatherFeeShare` covers exactly two things, settled by reading
its readers (`ContractModifiers.Fee`, `ContractModifiers.Threat` with `WeatherThreatShift`, and `CareerState.CompleteSortie`
line 415 on `SortieResult.WeatherFlown || NightFlown`): a chapter contract's rolled weather variant and a biome contract's
rolled night. The two never meet on one contract, since a generated contract rolls no variant and a chapter contract has
no rolled sky, and the "or" pays one share at most. The overlay's share sits beside it under its own tunes and its own
result flag, so nothing is paid twice. Tests: `CareerWeatherRollTests.ABadWeather_PaysItsShare_OnTopOfTheNights_NoSkull`
(rain 2100, storm and sandstorm 2200, heavy and clear 2000, a stormy night 2500 with one skull, an overridden storm 2000
and 2300 at night, an unpaid storm 2000 on a 2000 base), `AnAirRacesKind_PaysNothing`, and
`ASortieFlyingTheRolledStorm_IsPaidTheBoardsFee` (the debrief pays the board's fee with `OverlayFlown`, the base without).
The `career-weather-flown` suite's islands rain patrol also checks `MissionSpec.OverlayFlown`. Pinned fees that moved on
purpose: `CareerWeatherRollTests.BiomeContracts_KeepEveryOtherModifier` hashes the fee without the kind
(`m with { Overlay = null }`), since it pins every modifier but the weather and its hash stays the one taken before the
roll; `CareerTimeRollTests.ARolledNight_PaysTheWeathersShare_AndAddsASkull` picks the first appalachia night that rolled
no paying kind, since its first night rolled a storm and now pays 2500, not 2300. No engine suite pins a biome contract's
fee.

**Verified.** The complete battery on the merged tree at `2da4c865a` passes: 11432 unit tests, 616 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** A contract that rolled rain pays 5 % more, and one that rolled a storm or a sandstorm pays
10 % more, added to night's 15 %. A weather set by the flag pays no share.

**Evidence (confidence: lead-only).** `CareerTunes.WeatherFeeShare` is 0.15 and
`WeatherThreatShift` is 1 (`CareerTunes.cs` lines 376 to 378), and a rolled night adds both (line
382). `ContractModifiers` carries an `Unpaid` flag and `RolledNight` reads it (lines 154 and 183),
which is how an overridden night pays nothing.

Read from C10: the rolled kind is `ContractModifiers.Overlay`, and `OverlayOverridden` is true once `CareerDirector` finds
`WorldSpec.Weather` differs from it (a `--weather=` launch). It is set on the director's copy only, beside where
`MissionSpec.RolledNight` is set, so the fee share follows the night's path from there. An air race carries a kind with
`Unpaid` set.

**Approach.** Add three fee-share tunes and add the rolled kind's share where night's is added. Add
no threat shift. An overridden weather sets the modifiers unpaid for the weather share.

**Model recommendation.** Opus.

**Verify.** `CareerWeatherRollTests.ABadWeather_PaysItsShare_OnTopOfTheNights_NoSkull`, `AnAirRacesKind_PaysNothing`
and `ASortieFlyingTheRolledStorm_IsPaidTheBoardsFee`.

**⚠ Traps.** `WeatherFeeShare` is the existing night and chapter-weather share despite its name. Settled: it is added
once for a chapter variant or a rolled night (`ContractModifiers.Fee`, `CareerState.CompleteSortie`), and the overlay's
share is a separate term, so a chapter job's "rain, fog" sky and an overlay cannot pay one share twice.

## C14 ☑ AI sight is cut inside the weather

**Landed.** `CareerTunes.RainSight` 0.8, `StormSight` 0.6 and `SandstormSight` 0.5 (`CSVM/src/Session/Career/CareerTunes.cs`)
are TUNE. `CareerDirector.WeatherSightOf` gives the share for the kind that flies (`spec.World.Weather`, so a
`--weather=` over a contract cuts as a rolled kind does), on the sorties `SightOf` gives night's: a career sortie that is
not an air race. A cloud cover, no weather, a free flight with `--weather=`, Instant Action, the campaign and
multiplayer get 1. The one named ceiling is `WeatherState.WeatherCeiling` (`CSVM/src/Effects/Weather.cs`): `RainCeiling`
under rain and storm, the highest zone's `FogHigh` after the overlay under a sandstorm, null otherwise. Night's share is
baked into the stored ranges once, so the weather's, which depends on where each plane flies, is a launch-scoped static,
`CSVM/src/Flight/Ai/WeatherSight.cs`, set in `GameSession.BuildFlightRigs` beside `ScaleDetection` and cleared at the
session's exit. `WeatherSight.Range` cuts a range when the watcher or the target is below the ceiling and leaves it
exact when both are above. Its readers: the jet scorer's gate in `AiTargetRanking.Score`, `GunnerAcquisition`'s
assigned-target and withdrawal gates, `TurretController.AcquireTarget` and `OfferPass`, `ZvzBotObjective.Pick`'s pursuer
gate, and `Opposition.StepLeashes` for a default engage range (an authored one is cut by neither). A surface hull's guns
(`SurfaceGunner`, the `Other` scorer) keep their radius, as at night. Both sides' AI are cut; the player's view is not.
The share multiplies with night's, since night's is already in the range handed in, and `WeatherSightOf` raises it so the
two leave no less than `CareerTunes.MinSight` 0.4 (a stormy night inside: 0.4). No
distance sleep or skip was added; the test is two comparisons. Tests: `CSVM.Tests/WeatherSightTests.cs`, the
`career-weather-sight` suite (`CSVM/src/Testing/CareerSuites.cs`); `career-night-sight` now picks a night strike that
rolls no rain or storm, since its first night strike rolls a storm and its wingmen then fire nothing in the suite's
60 s. Docs: `docs/career-mode.md`, the `Flight`, `Session`
and `Effects` architecture entries.

**Verified.** The complete battery on the merged tree at `2da4c865a` passes: 11432 unit tests, 616 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run.

**Original approach (kept for reference).**

**Goal.** A pilot, turret or flak gun notices a target at 80 % of its range in rain, 60 % in a storm
and 50 % in a sandstorm, when the watcher or the target is inside the weather. Above it both see at
full range. The share multiplies with night's.

**Evidence (confidence: lead-only).** `CareerTunes.NightSight` is 0.6, "the share of its range a
pilot, turret or flak gun of either side notices a target at on a career night" (`CareerTunes.cs`
lines 391 to 393). Settled: night's share is applied once, sortie-wide, to the stored ranges (`TurretDefs.ScaleDetection` in
`GameSession.BuildFlightRigs`, the pilots' `AiModeMachine.AttackRange` through `FlightRosterPolicy.Sight` and
`InstantActionRuntime.ApplyActorVolumes`, and a leashed plane's default engage range, `Opposition.EngageOf`). The checks
that read those ranges are `AiTargetRanking.Score`, `GunnerAcquisition`'s three direct gates, `TurretController`'s two
detection gates, `ZvzBotObjective`'s pursuer gate and `Opposition.StepLeashes`.

Read from A3: the rain and storm ceiling is `WeatherState.RainCeiling` (the biome's `CLOUD_LAYER` top, islands
2500 m, appalachia 2700 m), null when no overlay rain falls.

**Approach.** Add three sight tunes. At the notice check, multiply the range by the kind's share
when the watcher's or the target's altitude is below the weather's ceiling: the dust layer's top for
a sandstorm, the cloud layer's top for rain and storm.

**Model recommendation.** Opus.

**Verify.** `WeatherSightTests` and the `career-weather-sight` suite (see Landed).

**⚠ Traps.** Night's share is sortie-wide and weather's is by altitude, so the two cannot share one
precomputed factor. Whether the cut applies outside the career (a scenario or a flag launch) follows
whatever night's does today. Settled: night's applies on a career sortie only (`spec.World.Career`, not a career air
race), a career-launched scenario and a co-op guest's career spec included; the weather's applies on exactly those.

# Wave D, authoring and close

## D15 ☑ The scenario editor's weather field

**Landed.** `Scenario.Weather` (`CSVM/src/Session/Career/Scenario.cs`) is a nullable `BiomeProfile.WeatherKind` beside
`Time`, null meaning the map's default. The file holds it as `world.weather`, the kind's lower-case name, written only
when it is not the map's default (`DefaultWeather`: `light` on a biome, `authored` on a chapter), so a file without it,
which is every file saved before the field, reads with none and writes back byte for byte. `WeatherKinds(map)` is what a
map offers (a biome's profile kinds, none for a biome with no sky of its own, a chapter's `BiomeProfile.ChapterKinds`),
and `WeatherOn(map, kind)` normalises a kind to a map: null for the default or a kind the map lacks. The reader refuses a
word that is no kind (`world.weather: unknown weather "fog"`) and a kind the map does not offer
(`world.weather: plains has no rain weather`), as it refuses a bad time or a time on a chapter; the default named outright
reads as none. The editor (`ScenarioEditorScreen.cs`) has a Weather row under Time, an option list of the map's kinds
with the saved one picked, live on a chapter as on a biome, named by the board's words from `career_contracts.weather_*`
(clear, cloudy, overcast, rain, storm, sandstorm) and the editor's own "light cloud" and "as authored", each capitalised
as the Time row's are (the editor's text is English in code, as its neighbours are). A map change runs the weather through `WeatherOn`, so a kind the new map lists
stays and any other goes back to its default. A refusal on `world.weather` is headed Weather. A flown scenario reaches
`WorldSpec.Weather` through `CareerSortieSpec.Weather`: a test flight from `ScenarioTestFlight.SpecOf`, a board scenario
from `CareerSorties.SortieOf` through the new `CareerSorties.ScenarioWeather` (the library's file by id and hash,
`UniqueContracts.ScenarioOf(string?, string?)`). Precedence: `--weather=` first, then the sortie's kind, then the
default. The sortie's kind is either a contract's roll or a scenario's field, never both, since a scenario contract rolls
none: `ContractModifiers.Authored` carries the file's kind as its `Overlay` (`OverlayAuthored`), so the board and the
orders slip name it and it pays its hazard share as a rolled kind does, while the scenario's night still pays nothing.
The AI sight cut applies as on any career sortie. A file naming a kind its map lacks is refused on load. Docs: `docs/guides/scenario-editor.md`, `docs/formats/scenarios.md`, the
`Scenario.cs`, `ScenarioTestFlight.cs` and `ScenarioEditorScreen.cs` entries. Tests: `CSVM.Tests/ScenarioTests.cs`,
`ScenarioTestFlightTests.cs`, the `scenario-editor-weather-row` suite (`CSVM/src/Testing/ScenarioEditorSuites.cs`).

**Verified.** The complete battery on the merged tree at `2da4c865a` passes: 11432 unit tests, 616 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run.

**Original approach (kept for reference).**


**Goal.** A scenario saves a weather, the editor offers the kinds its map lists, and a scenario
saved before the field existed loads and flies as before.

**Evidence (confidence: lead-only).** A scenario carries `Time` with `Day` as its default
(`CSVM/src/Session/Career/Scenario.cs` lines 82, 135, 231 and 370 to 391: written only when not the
default, read as optional). The editor offers the time on a biome and forces `Day` on a chapter
(`ScenarioEditorScreen.cs` lines 1066 to 1067 and 1094 to 1096, `IsBiome` at line 304).

**Approach.** Add a weather field beside `Time`, written only when not the map's default and read as
optional. The editor lists the map's kinds: a biome's from its profile, a chapter's fixed set with
"as authored" first. Unlike the time field, the weather field is live on a chapter.

**Model recommendation.** Opus.

**Verify.** <TODO: a scenario round-trip test with and without the field, and an old scenario file
loading unchanged>

**⚠ Traps.** Changing the map in the editor must reset a weather the new map does not list.

## D16 ☑ A co-op guest flies the host's weather

**Landed.** How a guest builds its spec, by path. (a) A career contract: `CareerCoop.Read` rebuilds the sortie from the
word and rolls the kind again from the seed and stage (`ContractModifiers.OverlayOf(CareerSortieSpec)`), as C10 left it;
`GuestSpec` stages it through `FromCareerGuest`, or `WithCareerRace` for a race. The guest flies the host's kind.
(b) A career-launched (board) scenario: the word carries the scenario's id and file hash (`scenario`, `scenarioHash`), never
its text, and the guest flies the mission from its own library's copy (`UniqueContracts.ScenarioOf`). `OverlayOf` now reads
the weather from that same copy (`CareerSorties.ScenarioWeather`), so the guest flies the host's kind with no wire change,
the precondition being the one the mission already has: the guest holds the same file. A scenario test flight
(`ScenarioText`) is not sent in the word, so it carries no scenario to a guest at all. (c) Every other co-op launch: a
Legends act and the campaign co-op fly the campaign, which takes no weather (`WorldSpec.WeatherKinds` is empty), and
multiplayer and free flight have no weather choice (decision 2). No other co-op path carries a sky. Host flag overrides:
`--sky=` does not reach a guest, so `--weather=` is left alone too, and under a host's `--weather=` host and guest fly
different kinds; `docs/cli.md`'s `--weather=` bullet says so. The AI sight cut follows the flown kind:
`CareerDirector.WeatherSightOf` reads only the spec's `World.Career`, `CareerRace` and `World.Weather`, and the test
asserts host and guest specs of a storm scenario give the same share. No wire change.

**Verified.** The complete battery on the merged tree at `2da4c865a` passes: 11432 unit tests, 616 in-engine suites with engine errors clean, and 13 goldens hash-identical against baseline `ec5062557`. The release tier did not run.

**Original approach (kept for reference).**


**Goal.** In a co-op career sortie or scenario the guest sees the host's weather, with nothing new
sent.

**Evidence (confidence: lead-only).** The decision rests on the guest deriving the weather from the
contract seed or the scenario it already receives. The session did not read the co-op launch path.
Settled, see Landed.

Read from C14: the guest computes the same cut, since `CareerDirector.WeatherSightOf` reads its spec's
`World.Career` and `World.Weather` and the ceiling comes from its own laid sky; a host's `--weather=` override does not
reach it, so there host and guest cut differently until D16 sends the kind.

Read from C10: the guest builds its spec from `CareerCoop.Read`, which receives the rolled sky's name (`sky` key) but not
the kind; it rolls the kind again from the seed and stage (`ContractModifiers.OverlayOf(CareerSortieSpec)`), so nothing new
is sent. A host's `--weather=` and `--sky=` both stay on the host. A scenario sortie rolls no kind, so D15's scenario
weather needs its own path to the guest.

**Approach.** Confirm the derivation and add a test. If a host's flag override does not reach the
guest, send the kind the way the overridden sky is sent, or report that it is not.

**Model recommendation.** Opus.

**Verify.** `ScenarioContractsTests.ABoardScenariosTime_IsNamedAndFlown_BySoloAndGuest_AndPaysNoNightShare` (a board
scenario's storm, solo and guest, with the same sight share) and `CareerWeatherRollTests` (a contract's rolled kind, solo
and guest, sortie and race).

**⚠ Traps.** The flash timer of A4 is per machine unless seeded from shared state; decide whether
guests must see the same flashes.
Read from A4: the flash timer draws from the session's `lightning` stream, a function of that machine's master seed and
frame count, so host and guest flash at different times and nothing is sent.
<TODO: ask the user whether co-op flashes must match>

## D17 ☑ Look round and player documentation

**Landed.** The owner passes every weather kind as built, a storm at night with its strikes included, so no value in
`CSVM/data/weather_kinds.json` moves on the questions below. The headset was not named in that verdict.

Documentation, each value read from the code or the data it names:
- `docs/cli.md`: the `--weather=` bullet names the storm's bolts, the sandstorm's dust layer and the fee share an
  overridden kind does not pay, within the 600 character cap.
- `docs/guides/scenario-editor.md`: the Weather row adds what a storm and a sandstorm are, the shorter AI sight, and
  that the board neither names a scenario's weather nor adds to its fee.
- `docs/generated-biomes.md`: a new section "A biome's weather" (`sky.weather`, `sky.dust_colour`, the default, the
  weights, and that cover and rain stand in the state's `CLOUD_LAYER` and the dust in `ZONE1` `FOG_ALTITUDE` times
  the record's `fog_altitude`). "A second sky in a time" no longer says weather joins a biome as states.
- `docs/career-mode.md`: a new "Weather" heading under "Time of day" (the biome roll, the board and briefing labels,
  rain 5 %, storm and sandstorm 10 %, air races, scenarios, event sorties) over the sight paragraph C14 wrote. The
  repo has no career guide for players under `docs/guides/`; this page is the career's only documentation.

The montage is in `.scratch\plan-weather\D17\sheets\` (copied to `Z:\CSVM\.scratch\plan-weather\D17\`, with the raw
captures under `raw\<biome>-<time>-<kind>-<mode>\<pose>.png` and the scripts that took them). Every capture is a
`--det --freecam` launch through `RunProbe.ps1` at 1280x720 on this tree, 92 launches, all exit 0. Every sheet has
Enhanced on the left and Original on the right, and Enhanced means Volumetric Clouds at half unless the sheet says
off. `--det` drops the saved options, so Cloud Shadows are off in every Enhanced cell.

| Sheet | What it shows | What its pose cannot show |
|---|---|---|
| `islands-below.png`, `appalachia-below.png` | Six kinds by day, then rain and storm at night, from 400 m and 900 m, under the layer | Motion, the cockpit, a flash (the frames end before 4.27 s), dawn and dusk |
| `plains-below.png`, `desert-below.png` | Four covers and the sandstorm by day from 290 m and 300 m, the sandstorm toward the sun, the sandstorm at night | The desert's sandstorm cells hold nothing but dust: nothing stands inside the 900 m sight at that pose |
| `islands-above.png`, `appalachia-above.png` | Light, medium, heavy, rain and storm by day from 3200 m and 3400 m, over the layer | The climb through the layer, the layer at night |
| `plains-above.png`, `desert-above.png` | Light, medium and heavy from over the layer, the sandstorm from 1040 m (60 m over its 980 m top) and from 3400 m and 3800 m, and from 1040 m at night | The climb through the dust's band, the top seen along the horizon at dawn or dusk |
| `c1-below.png` | C1 as authored, clear, medium, heavy, rain and storm from 500 m | Other chapters; C3 and C5 have no cloud layer and were not captured again |
| `c1-above.png` | The same kinds but clear from 2300 m, over Enhanced's layer (970 to 1870 m) and Original's deck (970 to 1124 m) | Original's fog hides most of its deck from that height |
| `c1-1400m.png` | The same from 1400 m: inside the layer under Enhanced, over the deck under Original | It is not an above view under Enhanced |
| `flash-islands.png` | The first seeded flash, frames 257, 258, 260, 268 and 278, bolt 1880 m off, by day from under the deck | One flash at one distance, by day; no thunder |
| `islands-enhanced-volumetric-off.png`, `c1-enhanced-volumetric-off.png` | Enhanced with Volumetric Clouds off, which is the option's default and draws the cover as cloud cards, below and from the above pose | Only islands and C1 |

**The questions asked.** Each is of the sheet named; all are accepted as built.

Biomes from below (`<biome>-below.png`):
1. Clear, all four biomes: is a cloudless sky right for the most common roll? Under Original graphics clear and light
   cloud are the same picture on every biome, since light draws no cloud there. Accept that, or should light draw a
   few puffs under Original?
2. Medium, Enhanced, all four biomes: broad flat-based clouds with dark bases. Is that enough of a step from light?
3. Medium, Original, all four biomes: round soft puffs, large and blurred near the eye, pale blue on the islands and
   the plains and cream over the desert. Accept the puffs' size and tint?
4. Heavy, Enhanced: a grey deck with darker patches that ends in a line above the horizon, with a paler band of fog
   between it and the land (strongest over Appalachia and the islands). Accept the band, or must the deck reach the
   horizon?
5. Heavy, Original: a lumpy pale ceiling with one faint level seam above the horizon. Accept?
6. Rain, islands and Appalachia: is the fall's density right, and are the streaks nearest the eye too long? Under
   Enhanced the islands' ground stays bright green under the rain deck. Should it darken?
7. Storm by day, islands and Appalachia: Enhanced draws a near-black deck over a lit ground with a bright fog band
   at the horizon, and Original draws one even dark grey. Which is the storm, and should the Enhanced ground
   darken?
8. Rain and storm at night, islands and Appalachia: the frames are nearly black but for the streaks. Is a stormy night
   too dark to fly?
9. Sandstorm by day, plains and desert: sight is about 900 m and the desert pose shows only dust. Is it dense enough,
   or too dense for a sortie that starts inside it? The grit is brighter and more orange under Original than under
   Enhanced. Which colour is right?
10. Sandstorm toward the sun: a small dim orange disc with no glare. Accept?
11. Sandstorm at night, plains and desert: dark brown murk. Accept, once the plains' grey cell is explained?

Biomes from over the layer (`<biome>-above.png`):
12. Heavy and rain, Enhanced: one white rolling deck, the same picture for both. Accept?
13. Storm, Enhanced, islands and Appalachia: grey towers on a flat grey floor, with the cloud in shadow near black.
    Is that a storm's top, or does the floor need relief and the shadow more light?
14. Heavy, rain and storm, Original: the same white puff field under a blue sky for all three, so a storm looks fair
    from above. Accept?
15. Sandstorm from over its top, both modes: a flat tan floor with no structure and a soft level edge, hiding the
    ground. Accept, or does the top need relief?

C1 (`c1-below.png`, `c1-above.png`, `c1-1400m.png`):
16. Clear: the painted dome's navy zenith and pink band show, which reads as dusk in both modes. Is that C1's clear?
17. Medium: under Enhanced it is the authored sky unchanged, from below and from above. Under Original it draws orange
    puffs where the authored sky has an orange band. Accept both?
18. Heavy, rain and storm, Enhanced: a dark deck with a few small white patches in it. Accept the patches?
19. Heavy, rain and storm, Original: the fog closes to a few hundred metres and the frame is grey but for the near
    ground. Is a C1 storm flyable under Original?

The flash and Volumetric Clouds off:
20. `flash-islands.png`: the bolt forks from the deck to the ground and fades over about 20 frames. Under Original the
    whole frame turns pale blue-white at the peak, and under Enhanced the deck lifts by a step. Are the bolt's
    width and the flash's strength right in each mode?
21. `islands-enhanced-volumetric-off.png`: the storm's deck is mid grey over a bright ground, far lighter than with
    the volumetric clouds on. Should the three ways a storm draws (volumetric, cards under Enhanced, Original) agree
    in darkness?

Judged at the controls, since no still shows them, all but the headset: the rain and the grit
in motion from the cockpit, the climb out through a deck and through the dust's top, a storm's flashes over a
minute of flight, and each of those in the headset.

**Verified.** Not yet: the user's verdicts on the sheets are owed. `CheckDocEntries.ps1`, `CheckEncoding.ps1`, `CheckItemIds.ps1` and `CheckCommentCaps.ps1` pass on the documentation, and the item changes no code.

**Original approach (kept for reference).**

**Goal.** The user has judged every kind on every map that lists it, and the flag, the scenario
field and the career's weather are documented for players.

**Evidence (confidence: lead-only).** Look judgements are the user's. The flag belongs in
`docs/cli.md` beside `--sky=`, and the scenario field in `docs/guides/scenario-editor.md`.
Read from A6: both graphics modes draw every kind's cloud cover. Two player-facing differences stand: light cloud on a
biome draws no cloud under Original graphics (the biome sky has none of its own there) while Enhanced draws scattered
cumulus, and a chapter with no cloud layer (C3, C5) shows an overcast as its greyed dome alone.

**Approach.** Capture a montage per biome of its kinds at day, plus night for rain, storm and
sandstorm, and one chapter under both graphics modes. Ask the user for a verdict per kind and tune
the table. Update `docs/cli.md`, the scenario editor guide and `docs/generated-biomes.md` (a new
biome's weather weights and dust colour).

**Model recommendation.** Fable. The item is captures read by eye and player documentation checked against the code,
with no code change.

Read from A5: a sandstorm's dust tops out at 980 m on plains and desert, and a biome sortie spawns at 600 m, inside
it. Over the top a pilot is in the sky's own light with full sight, and the ground is hidden under the tan floor.

**Verify.** The user's verdicts. `CheckDocEntries.ps1` passes on the `docs/cli.md` bullet.

**⚠ Traps.** Do not park a kind on a metric; the montage and the user's answer close it. Collect any
owed at-the-controls checks into one batch at the end.
