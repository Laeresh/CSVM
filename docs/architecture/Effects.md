# Effects

Particle systems: the puffer emitter and its GPU renderer seam, the ambient cloud clutter field, precipitation, and the mission wind that drives them.

One `## src/...` entry per module, body at most 8 lines, 12 for the highest-traffic modules.

Traps do not live here; the rule is in `docs/architecture.md`.

## src/Effects/Puffer.cs
The engine's billboard-particle emitter, read from `PUFFER_STATE` blocks by `PufferState.Load` or
`FromAnimEvent` (`Mech3/Files/PufferState.cs`): `Puffer.Create` bakes the frame atlas and each frame's blend (the texture's additive
bit) into an `IEmitterRenderer` (`EmitterRenderer.cs`); this class owns only the CPU integration.
The authored state picks burst, distance-trail or sustained mode; callers drive it through
`Emit`/`Stop`, `Burst` and the hard-kill `Clear`, and `CreateWith` reaches all three with no atlas,
archive or GPU. The bake also says which frames are grey sprites, for a biome's night. `_Process` writes the frame's draws farthest-first against pane 0. `Create`'s `stream` names the scatter's `Rng` stream, drawn in `Init`. `BirthAlpha` is
an opacity each particle keeps from birth, 1 except on the code-built exhaust trail. A puff laid past where a realtime frame draws its host waits for the host (`Utils/RenderPoses.cs`). `FollowAlphaDepth` bakes an archive's atlases again in place when their frames change depth on a live switch. Where `EffectAmbience.Redraw` lends puffers for its state (`AirBlasts.cs`), `Emit` runs those in its place. The distance fade, the accumulator, the pools and the two unauthored-interval constants carry their own constraint. Keys and decode: [../formats/effects.md](../formats/effects.md), [../org/puffer.md](../org/puffer.md).

## src/Effects/WorldWind.cs
Two types delivering the mission's authored wind to every puffer. `WorldWind` is the gust model, a
static base vector plus a horizontal random-walk gust stepped once per frame off its own `Rng.Wind`
stream, authored in `weather.zrd`'s `WIND` block (schema:
[../formats/weather.md](../formats/weather.md); decode: [../org/weather.md](../org/weather.md)).
`EffectAmbience` is the seam holding the per-frame state a `Puffer` reads, the wind and every
pane's camera pose. `GameSession` owns the one instance and `WeatherRig.Tick` writes it per frame;
the world build's emitter factory closes over that same instance, so its emitters fade and cull
like the player's own. `Still` is the camera-less null object an unwired puffer reads. Under Enhanced it also holds the emitters burning a fire column, and `SubmitFires`, a `WorldLights` source, lights each. Read `Puffer.cs` next.

## src/Effects/PufferEmitterFactory.cs
The one real implementation of the animation layer's `IEmitterFactory` seam (`Mech3/Anim/IEmitter.cs`):
`Create` turns a `PufferState` into a sustained `Puffer` wrapped as an `IEmitter`, parented under
the world root and reading the session's `EffectAmbience`. The seam is owned below, so the
animation runtime drives emitters without naming this layer; `GameSession` and the test harness
hand the factory in through `WorldSession.Options`. A texture-less state is a stub and builds nothing.

## src/Effects/EmitterRenderer.cs
`Puffer`'s lower seam. `IEmitterRenderer` takes live particles (`Attach` sizes the pool, `Grow`
re-sizes it, `Write` per particle, `Show` publishes the frame), reaching the three emitter modes
without a GPU via `RecordingEmitterRenderer`. `MultiMeshEmitterRenderer` draws them as MultiMeshes of camera-billboarded quads, over one
process-wide unit quad and one compiled shader per blend and soft pair, with a twin per graphics mode that a live switch moves the layers onto (`SceneBuilder.RegenerableShader`) while the per-column gain and grade are read per particle, and owns that shader: quad-rim fade, flipbook column from
per-instance custom data, the soft-particle depth fade, `csky_srgb_to_linear` on the `COLORS` ramp, the two per-column marks Enhanced Graphics grades by (`IsFireSprite`, an ALBEDO gain over the glow threshold that the mixed alpha's clamp carries through; `IsSmokeSprite`, a `csky_sun_dir` gradient across the quad in the mix variant alone, clamped under that threshold: the faithful text carries neither term), the world light a biome's night lays on smoke under Original (`NightLit`, `NightShare`, a mix text of its own), the
mission's distance fog off the sky's globals, and a mixed alpha that lands on DX7's byte-space mix. Blend arrives per atlas column from `Puffer.Create`,
keeping this seam free of `TextureArchive`; `DrawUnseen` draws one mixed particle of no size from the load on, so its shaders compile behind the load screen; a column set spanning both draws one MultiMesh per
blend, each in write order and depth-sorted on its cloud's AABB centre. Under the stereo path the quad and the smoke grade take `Mech3/Scene/StereoFacing.cs`'s basis instead. While the volumetric slab stands, `DrawPriority` puts every layer after it, with the weapon sprites (`Flight/Weapons/Projectile.cs`), and the Enhanced text dims each particle's alpha by the slab's transmittance from the eye to it (`csky_pc_veil_at`, exactly 1 with no slab), through `VeilDecl` and `VeilSet`, which the weapon twins share. A mix layer then wears a text of its own (`SlabMixComposite`), which composites against the cloud rebuilt from the march's trace (`csky_pc_trace*`, published by `Session/World/VolumetricClouds.cs`), since the screen copy holds no cloud. Read `Puffer.cs` next.

## src/Effects/FogVolumeClutter.cs
The ambient cloud field, entirely authored: `fogvol.zrd`'s weighted clutter table laid on a
staggered lattice over every unflagged polygon of every `fvol*` volume, one alpha-blended
MultiMesh per sprite kind, plus a map-edge continuation
(`ExtendPastMapEdge`/`EmitExtensionRegion`) past the map rim for a map-spanning slab. Templates
resolve through `ClutterBuilder.FindTemplateRoot`. `BandData` packs each sprite's own face normal
and the one draw both `far_fade_range` pairs are interpolated with into a custom-data slot, which
`csky_clutter_fade_alpha_angled` turns into the view-angle fade; that draw takes its own
`Rng.CloudBands` stream. The shipped field is that decoded lattice plus a remake-only X/Z offset per card (`ShippedJitter`, 30 m, overridden by `--cloud-jitter=`), drawn off `Rng.CloudJitter` and reaching no other population. The quad is posed by `csky_facade_spherical` (`shaders/csky_facade.gdshaderinc`), a world-up look-at standing in for the original's SphericalY tracker, which reads the eye's position and not its basis, so neither the camera's roll nor a sideways move turns a card ([../org/cloudCards.md](../org/cloudCards.md)). A `lighting: true` card (C1C, C2B, C5) carries its three authored normals and takes the original's per-vertex `AMBIENT + DIFFUSE x max(N.L, 0)` through that same pose off `WeatherRig`'s uncollapsed globals, never `csky_world_light` ([../org/vertexLighting.md](../org/vertexLighting.md)). Under `GraphicsMode.Enhanced` alone, `ShaderCode` layers a grade by the global `csky_sun_dir` over either variant, leaving the faithful and lit text byte-identical (under the stereo path the grade reads its gaze and sun offset off the card's own pose, `Mech3/Scene/StereoFacing.cs`), and draws both kinds from the deck pool of rendered puffs (`Mech3/CloudPuffs.cs`), tinted by the authored mask's colour, each card picking its puff, tilt, mirror and size off a hash of its own position, and darkening toward a night zone's fog over its authored band ([../org/weather.md](../org/weather.md)). `FollowGraphicsMode` moves each kind onto the card shader for the standing mode, one compiled per text and kept, and writes its pool and cull margin again; `WarmOtherMode` compiles the other mode's ahead. Gating: `GameSession`/`WorldBuilder`/`WeatherRig`. Schema: [../formats/fogvol.md](../formats/fogvol.md).

## src/Effects/Ocean.cs
The Enhanced wave ocean on every chapter with a sea at y = 0 (`Ocean.Covers`, all but C4). A camera-centred polar
grid (Gerstner swell, drifting noise normals) replaces the sea-level base sheet and the surf ring over it, which step aside through
`csky_ocean.gdshaderinc` only where the ocean draws; C1's painted sea tiles hide the same way, while the opaque painted ramp tiles blend out by their world distance seaward of the waterline, read from the mask's inland image (`SceneBuilder.FadeCoasts`, fed the mask's profiles here); the sheet's colliders stay flat. One grid per zone-gate group, a priority level below the lowest base sheet; a spyglass disc (`ShaderText.FlatSeaEye`) sees the flat sheet and the wake and turbulence sheets,
which no pane draws while their hull holds a wake slot on the sim clock. Owns up to 16 ship slots, nearest the eye first: a calm zone over each
waterline (`OceanCalmZone.cs`, `OceanMovers.cs`) and the track its wake rides (`OceanWakeTrack.cs`). The shader text is
`OceanShader.cs`'s, from the chapter's `SeaState.cs`, on `csky_time`; its material binds the mask, tint, lift, surf (`surf_tex`) and zone textures, read over one `mask_rect`, and the mask's fetch plane (`fetch_tex`, `OceanMask.FetchTexture`) while the sea reads one. The sea also sets the `csky_ocean_surf` global (`OceanShader.SurfGlobal`), the surf lines' rate, whether the sea breaks surf and the swash's reach, which the painted coasts' swash reads. `Apply` takes a new sea live, recompiling only on
a text change. `Launch/OceanStage.cs` builds and drops it, with its cliff spray (`CoastSpray.cs`) as a child; `--debug-wake` sails a wake ship on an arc.

## src/Effects/CoastSpray.cs
Remake-only spray where the breakers meet the cliffs rising off the painted coasts, a child of the `Ocean`, so only Enhanced at
`waves` builds it, none where the sea's `spray` is 0 (C3's), and drawn only while the sea breaks surf and sprays. It stands at the mask's spray sites (`OceanMaskRaster.SpraySite`), each
breaker firing when `OceanShader.SurfArrive`, `csky_surf_arrive` in C#, starts a cycle there. `Default` is the mechanism: `Sprites` bursts
the original's `splasher` puffer (`huge_splash.json`'s `hg_splasher`, retuned TUNE: fewer, lower, shorter) from a pool of 24 on its own
`Rng.CoastSpray` stream within 1,200 m of a pane, dropping a burst when none is free; `Sheet` draws one MultiMesh of upright quads whose
`OceanShader.SprayCode` shader raises and drops each on the same phase. Bare sites (quays, rock off every painted coast) draw only
with `--coast-spray=…,quays`, which a generated sea (a coast or an archipelago) always takes (`Launch/OceanStage.cs`).

## src/Effects/OceanSeas.cs
The shipped per-chapter seas, `CSVM/data/ocean_seas.json`, read through `res://` at each sea chapter's build: one
object per chapter (`Chapters`, which `Ocean.Covers` reads) holding only the fields that differ from the defaults.
A missing entry or field takes the default; an unknown chapter or field, a non-number and a clamped value are each
a `world` warning. `WithEntry` rewrites one chapter's entry in place for the ocean lab's Save, keeping every other
key and its order, skipping comments as the read does, and refusing a file it cannot parse rather than replacing it;
`SourceTreePath` is null in an exported build. `OceanSeasTests`. Read `SeaState.cs` next.

## src/Effects/ZoneLighting.cs
One weather zone's Enhanced lighting tune: sun and ambient energy multipliers in place of the
conversion factors, sun, ambient and sky tints over the decoded colours, a bearing offset, the AgX
exposure and white, the Post-processing grade, a cloud tint, a gain on the unshaded vegetation's light (`vegetation_light`), and the shadow softness, distance, biases, splits, fade start and strength.
Five fields read only under an option: `god_rays` and `fog_far` (Volumetric Clouds), `ambient_floor`, `self_lit_emission` and `sdfgi_energy` (Global Illumination), saved in the matching `clouds` or `gi` layer of `LightingTable.cs` and never another (`Field.Layer`).
The defaults are the untuned Enhanced look, which `Launch/EnhancedLook.cs` and `Session/World/WeatherRig.cs` read.
Its field table drives the lighting lab's sliders and the file's keys. `LightingDebug` beside it is
the `--debug-lighting` grammar, below `Spec` so `SessionSpec` can filter it. `LightingTableTests`.
Read `Session/World/LightingTable.cs` next.

## src/Effects/OceanShader.cs
The wave ocean's shader text from one `SeaState`, with no engine object touched: the swell, detail and foam patch
tables, the bending field, the coast ramps and the open sea's tint, written as literals; at the defaults it is the
ocean's tune byte for byte (`OceanShaderTests`), so nothing moves until a sea is saved. Every swell omega, detail drift, patch drift and surf line rate is rounded to whole cycles per `csky_time` wrap at any
setting. The swell's height is the swell ramp times one minus the surf coverage (`surf_tex`), zero where the authored ring is full against the land, which has no geometry below sea level to cover a trough; the wakes ride the ramp alone and the look (normals, foam) its own ramp. The sea's colour is the base texture's mean (its last mip) times the sea's tint at every distance, the shore and the fog included; no tiled sample of the texture is drawn, since a tiled texture reads as a lattice from the air. A surf strength above zero writes the surf into the fragment's foam over the authored ring: a wash dense against the land (the shore distance holds it dense within one mask texel, where the filter blends the ring's coverage into the land's zero) and thinning seaward, its outline read through a noise warp so no mask texel shows, and breaking lines along the shore distance that run toward the land, a whole number per wrap (`SurfLinesPerWrap`), bent and broken by still noise, at their mean under the footprint fade. Their phase where they reach the land is `csky_surf_arrive` in `csky_ocean.gdshaderinc`, which the ocean includes and calls with its rate as a literal, so its text folds to the expression it wrote inline; the painted coasts' swash calls it with the same rate from `SurfGlobal`, whose reach is `SwashReach` (TUNE). The whitecaps' lace breaks both at every distance, its cell whole octaves of theirs picked by the pixel's mean side. The foam moves on `csky_time` as the lines do: each lace octave's holes churn on a drifting noise field of its own scale, as the wake's foam churns, the wash's edge octaves drift apart, its coverage warp turns, and its density surges as each line reaches the land; every drift is whole periods of `foam_noise`'s repeat per wrap. The sheet's tint scales it; only the fog hands it back to the sheet. At the default zero strengths the text holds no surf. A shore train above zero (`shore_share`, `TrainLoop`) runs the swell's two longest waves (`ShoreWaves`, at their own whole-cycle rates) with their phase taken from the shore distance and their direction down its slope, two mask taps a texel on, so their crests run shoreward on every coast. The wind swell gives way to it by distance over `ShoreRadius`; the train also fades where the slope drops, past the mask's reach and on the medial axis between two coasts, so the crease where two trains meet stays calm. Each is held to its fetch from the fetch plane: the wind swell to the upwind fetch, the train to the seaward fetch. At the default zeros the text holds none of it and declares no `fetch_tex`. `SurfArrive` and `FoamNoise` spell the include's phase and noise in C# for the cliff spray, whose sheet text is `SprayCode` (TUNE: `SprayWidth`, `SprayHeight`, `SprayLead`, `SprayLag`).
Height, foam strength and roughness stay uniforms, set by `Ocean.cs`. Every noise reads `sea_hash`, an integer hash of the cell, so no lattice line cuts it; it and `foam_noise` live in the include beside the phase. `ship_wake` draws each moving hull's foam trail and the foam along its
V's arms from its track uniforms, its lengths scaled by the square root of the hull's length; the V's Kelvin waves sit
behind `WakeWaves`, which is off. `wake_foam` churns the trail's foam with the water's age, thins it with distance
and laces it up close. `WakeSamples` is the track's sample count.

## src/Effects/SeaState.cs
One chapter's sea as a record: every tunable of the wave ocean (swell, bending and detail, foam, coast and colour, surf, shore train and fetch)
with the ocean's tune as its default, and `Fields` naming each one's key, label, group, range and slider step for the
file, the flag and the lab. `Clamped`, which every path into the shader takes, holds each value in range, sharpness
times height at the fold limit (at the base group gain, so a grouped crest can still fold), and each coast ramp at
least 4 m wide within the mask's 160 m reach, so the narrowest look runs 0 to 4 m. The look may start at the land (0 m). The ramps measure the
mask's shore distance, from the land edge under a surf ring, where the shader also holds the swell at zero by the surf
coverage; C1B and C2 carry their own ramps in the file, their looks from 0 m (C2's full at 6 m). The surf's wash and line strengths default to zero, so only an entry that sets them (C1, C1B, C2, C3) draws surf, and only such a sea's painted coasts take the swash. `Spray` (1 by default, 0 in C3's entry) says whether its cliffs take `CoastSpray`. The shore train's height and both fetches default to zero, so no chapter draws a train or holds its swell to a fetch until its entry sets them (`SharesSwell`, `ReadsFetch`). `Written` is the sea at the file's precision, rounded toward a bound
it would otherwise pass. `WithOverrides` reads `--debug-ocean`. `SeaStateTests`. Read `OceanShader.cs` next.

## src/Effects/OceanCalmZone.cs
One ship's calm zone on the wave ocean: a box on the water along the hull's heading, grown over
world-space footprints (a mesh AABB under its global transform, or a point), with no engine object
touched. `Distance` and `Calm` are the shader's `ship_calm` in C#: no waves within a margin of the
box, full height a fade further out on a smoothstep. `OceanCalmZoneTests` hold the box and the fade.

## src/Effects/OceanWakeTrack.cs
One hull's track for the wave ocean's procedural wake, with no engine object touched: positions sampled at whole
multiples of `SampleSecs` of sim time, interpolated between the observations around each, so frame pacing moves no
sample. A gap, time running back or a jump restarts it standing. `Write` lays the samples out newest first with the
metres behind the hull and the age, led by a point back along the hull's heading so the bow's V turns with it, its
age taken from the travel since the newest sample so that frame pacing moves no value written, for
`Ocean.cs` to pass as uniforms; a track shorter than `MinSegment` draws no wake. `OceanWakeTrackTests`.

## src/Effects/OceanMask.cs
The wave ocean's shore mask at 8 m texels, baked once per built world (keyed on its `SceneBuilder`) and shadow-decal
rebuild. Owns sea coverage, the shore distance (exact to the coastline, every solid edge the water reaches, every face's waterline and every painted coast's waterline; by texel to a coast tile or a solid off the water), the sheet's baked tint (a sheet corner under one of C1's opaque sea tiles takes the mean, `OceanMaskRaster.TintUnder`: some are baked near black and would spread dark wedges into the open sea), each texel's
zone group where the sheet spans zone-gate layers, the surf ring and the ramps. The ring (`SurfaceClass.IsSurfTexture`, the `srf*` strip at sea level in C1B and C2) is open sea with its authored coverage `1 - u`, 1 at the land edge and 0 at its seaward edge, so the shore distance under it runs from the land; other sea-level water off the sheet stays shore.
A painted coast is the mask's own predicate, not `SurfaceClass.Of`'s: a sea-level triangle of a `TextureArchive.PaintedCoasts` texture with a profile, or of a sea tile (`IsPaintedSeaTile`, C1's `water1_trans*`). Its UVs are read with it, and once the profiles are known each corner carries how far seaward of the profile's crossing it lies, in fade widths (a sea tile's stand two fades out: sea with no coverage). An alpha strip's triangles also carry how far landward its sand stays translucent (`CoastProfile.Opaque`, in fade widths). A listed texture with no profile marks what `SurfaceClass.Of` calls it. Overlay passes are surfaces of their own, so C1's `cliff01_trans2` rock edge arrives as its own triangles.
A ramp is a base-sheet triangle rising from sea level to under `RampTop` (C2's harbour 1.03 m, C5's 3.03 m under the steinmann ship; C3's 13.17 m chute to its raised lake is no ramp), open sea the hide clears whole, and the grid rises with it to its quay. The walk also finds the wake sheets (and the turbulence sheets under the same ships), tile size and
lowest priority; hulls (`OceanMovers.cs`) stay out. A solid is a non-water triangle whose lowest corner stands under `OceanMaskRaster.SolidTop` (`RampTop` plus `HideHeight`); a bridge deck, a crane arm or a roof over the sea cannot touch the water and is no shore. A solid of a `TextureArchive.IsCliffRock` texture carries `Tri.Cliff`, the only face the spray pick takes as a cliff. `MarksSolid` leaves out C3's painted shallows (`TextureArchive.IsPaintedShallows`, `shore2`) lying flat on the sea, a decal of painted water that as a solid calmed a band off every coast it edges; its triangles rising off the sea stay solid. `Publish` hands mask, zones, rect and inland image (read by the swash and by the opaque ramp tiles' blend, `SceneBuilder.CoastRampMetres`) to the `csky_ocean_*` globals
the hide and the swash read (`SeaThreshold`); `Withdraw` restores the defaults (the inland default is all sea). The ring's and the painted coasts' coverage is its own R8 `SurfTexture` (one zero texel without either); the raster's inland image is the R8 `InlandTexture`, read back by `InlandAt`. `--dump-ocean-mask=` writes the mask, the tint, the surf and the inland image, and the fetch plane once a sea has read one. `FetchTexture` bakes that plane (`OceanMaskRaster.Fetch`) for a wind on first ask and again when the wind changes, keeping it with the mask's other planes. `Spray` keeps the raster's spray sites for `CoastSpray`. `Bake` takes the chapter's `TextureArchive` from `Ocean.Create`, and once the base texture is known reads each painted coast's profile (`TextureArchive.CoastProfileOf`) into `CoastProfiles`, logging each once.
Read `OceanMaskRaster.cs` for the texels and `Ocean.cs` for the sampling.

## src/Effects/OceanMaskRaster.cs
The mask bake's compute: world-space triangles in, the RG8 mask, RGB8 tint, R8 zone, R8 ramp lift, R8 surf and R8 inland bytes out, with no engine
object touched. Owns the triangle fill, the shore distance pass, the off-sheet tint and the zone bytes (a seam
between two groups, and a coast texel in the group of the sea beside it), and runs in row bands on the thread pool. A `Kind.Surf`
texel is open sea to the distance pass, draws in every zone group (`AnyZone`) as a `Kind.Edge` coast-tile texel does, takes no
tint of its own, and writes the triangle's interpolated surf coverage into the surf plane, the highest where triangles overlap. A `Kind.Coast` texel interpolates its corners' seaward distance: above 0 it is open sea in every zone group with coverage 1 less that distance (1 at the painted waterline, 0 a fade seaward), down to minus the triangle's `Opaque` it is an alpha strip's translucent sand, open sea that seeds the distance as land does (so its G is 0 and the sea in front still reads its distance to the waterline) with its coverage saturated, so the foam's texel edge lies under the opaque sand too, and below that a covered solid centre. Each triangle only marks the texel; after every triangle a band's rows are decided, land over sand over water where two coasts overlap, and the mark overrides every other kind there: its water side clears coplanar land (a solid within `SeaLevelBand`, the walk's own sea-level test) while a solid rising off the water keeps its texels and seeds, and its land side clears the tile or sheet beneath. So no triangle order or band count moves it. Its iso-line, where the seaward value crosses 0, is a coastline segment, so the sea in front of a painted coast reads its exact distance to the painted waterline. A coplanar solid's segments keep only their parts on no painted coast's water side (`Uncovered`, the raster's barycentric tolerance, the covered spans merged in sorted order), since that land is sea in the mask; a solid rising off the water keeps its foot. A texel off the sheet takes its tinted neighbours' mean, so the filtered tint does
not lighten the sheet's edge. An open texel's shore distance is the nearer of two. One is exact, to the coastline, each segment written into the texels within `ShoreReach` of it in every band: every solid edge whose two corners lie from 0.25 m below sea level to under `RampTop` (a quay's foot on a harbour ramp, level or rising along it as C2's do), and the cut through y = 0 of every solid face reaching more than 0.25 m to either side of it (a pier's, a seawall's or a hull's waterline). The other is a chamfer from the coast tiles, the texels nothing covers, every texel centre a solid covers, and the corner texels of a solid off the water (no corner at sea level, no face across it, no edge the water reaches); a coast solid's corner texel does not seed, as its centre can lie in the sea, so the water beside a quay, a pier or a beach reads no texel staircase. Inland edges under `RampTop` add segments no sea texel is nearer to than the shore. A solid whose lowest corner stands at `SolidTop` or above marks nothing. The inland image holds each texel's exact distance to the nearest coastline within `InlandReach`, where a painted coast's line is where it turns opaque (its waterline on a coast with no translucent sand), the edge of the sea the mask draws under a strip, so the swash climbs the sand that shows rather than the translucent sand the waves and their foam draw under. It counts only the half-texel pieces of each segment with an open-sea texel centre within a texel edge (an inland edge of flat land touching the sea at one end would otherwise carry the swash along all of it), signed by side (land or a solid is landward, a strip's translucent sand seaward), 128 on the line (`InlandByte`); a minimum over the segments near each band's own rows, so no order or band count moves it. The spray sites (`CoastSpray`) are points `SpraySpacing` apart along the foot, under `SolidTop`, of every solid face rising `SprayRise` at over 45 degrees: a cliff's foot is natural cliff rock (`Tri.Cliff`, `TextureArchive.IsCliffRock`: `cliff01`, `cliff1`) within `SprayFootGap` of a painted coast with a water side and `SprayReach` of a sea-facing painted waterline; a bare one (a quay, C2's `stacktop` breakwaters where they cross the beach, rock off every painted coast) has open sea a texel out from its face; sorted, then thinned, so no order moves one. `Fetch` turns the finished RG8 mask and a wind into the RG8 fetch plane, in texels saturating at 255: R the upwind fetch by one sweep down the wind's major axis, each texel reading the one a step back filtered across it, and the mask's edge counting as open sea; G, within `ShoreReach`, the seaward fetch, marched texel by texel along the shore distance's slope to the next land. A texel with no coverage or no shore distance is land, so a solid on the water shelters. `OceanMask.cs` collects the triangles and uploads the bytes. `OceanMaskRasterTests`
hold the banded bytes to a plain single pass.

## src/Effects/TerrainShadow.cs
The Enhanced terrain's baked sun shadow, a node under the world root. At the world build or on the switch to Enhanced, while
Shadow Quality casts, it collects the shadowless ground meshes `SceneBuilder` recorded (before the world merge swaps them), less every water surface and the painted shallows: the flat sheet cast its line one texel's drop under sea level, so a deep wave trough read as shaded,
runs `TerrainShadowRaster` once per distinct zone sun (`WeatherRig.SunOrientations`: the light aimed at the zone's dome sun or
moon card, else the authored `SUNLIGHT_ORIENTATION`), and uploads each as an RGH texture. `Publish` hands the live zone's texture, rect and penumbra pair to the `csky_terrain_shadow_*` globals, a texture only when it changes (Godot rebuilds every material reading a texture global on each write); the zone apply
(`WeatherRig.ApplyZone`) calls it again, a Shadow Quality apply reaches it through `ShadowQualitySetting.Revision`, and leaving
the tree puts the defaults back. `ShaderText.TerrainShadowLight` writes the `light()` the world-lit, water, ocean and ground
cover arms carry, Godot's own Lambert and Schlick-GGX with the sun scaled by `csky_terrain_sun` (the bake times `CloudShadow.cs`'s term); the Rich cards, models and clumps scale their sun
side by it and darken to the ambient share under the bake (`csky_terrain_unlit`, read once per stamp). The Enhanced aircraft arm carries it too, its share read per vertex at the world position (the cockpit pass's `light_origin`, the stereo interior's XR origin). `Strength` owns `csky_terrain_shadow_strength` (set by `WeatherRig.ShadowStrength`) and keeps its value, since the renderer reads no global back. `--terrain-shadows=off` leaves the `light()` out.

## src/Effects/CloudShadow.cs
The Enhanced cloud shadows' one owner, a node under the world root (`Launch/GameSession.cs`'s `BuildCloudShadow`). It writes
the five `csky_cloud_shadow*` globals `csky_cloud_shadow.gdshaderinc` declares: the pattern and darkness, the edge band, the
ambient share, the cloud lab's tint and the mission's cloud band. `csky_cloud_sun` multiplies into `csky_terrain_sun` and `csky_cloud_ao` into the
lit arms' AO, so the ground, water and buildings darken; the unshaded vegetation takes `csky_cloud_unlit` on its albedo, through `csky_terrain_unlit`. An aircraft's sun takes `csky_cloud_sun_aloft`: the flat pattern and the deck fade to clear through the mission's cloud band
(`csky_cloud_shadow_band`, zero with none), the volumetric heads keep their own march from the plane's height, and its ambient stays whole. It draws under Enhanced with `Utils/CloudShadowSetting.cs` on, in a mission with a
cloud field, placed clouds or a deck, outside a night zone (`WeatherRig.ApplyZone` calls `FollowZone`); otherwise darkness
0, which reads exactly 1. A cloudless weather kind is no cloudy mission, and one that thickens the sky is one on any map. Read every frame, so no shader is rebuilt. `Cover` is the flown weather kind's cloud cover (`WeatherState.Overlay.Cover`), laid over the tune's coverage as it is published (`Tune.Covered`), so the clouds, their ground shadow and the flat pattern thicken together and the cloud lab still edits the sky's own. `SunShare` is the sun's share through a sandstorm's dust over the first eye (`WeatherRig.SunThroughDust`, set by the session each frame), which the darkness and the ambient share are published times, so the shadows fade inside the murk; it is 1 under every other sky. Its tune and drift are the chapter's in the layer the Volumetric Clouds word names (`FollowLayer`, each frame and from `GameSession.FollowVolumetricClouds`), so a word change drops a live edit. `CeilingDriftOf` reads a scrolling dome's arrays.
Only shaders carrying the terrain shadow's `light()` read it, so `--terrain-shadows=off` drops it. Read `CloudShadowPattern.cs` next.

## src/Effects/CloudShadowPattern.cs
The cloud shadows' tunes and drift, with no engine object touched: the pattern's cell, coverage, darkness, softness and
ambient share (the noise itself is only in the shader), the volumetric clouds' head taper and deck sun and ambient shares, and the offset that drifts it (`Offset`, wrapped every `Cells`
cells of the tuned size). `ChooseDrift` takes the below-deck ceiling's scroll (`CeilingDrift`, each triangle's UV-to-X/Z
map, its top put at the band centre), else the authored wind's sideways part, else `FixedDrift`. Every tune is TUNE. A
session draws one `Tune`: the constants, or the chapter's entry from `CloudShadowChapters.cs`, whose speed and heading
(degrees from +X toward +Z, as the sea's wind) replace the mission drift's own where set. `Fields` is the one table of
each tune's key, label, range and format, which the file, `Tune.Clamped`, `Tune.Describe` and the cloud lab all read. `Tune.Covered` adds `CoverStep` of coverage per unit of a weather kind's cover past 1, the same step on every sky.
`CloudShadowPatternTests`.

## src/Effects/GlobalIllumination.cs
Godot's real-time global illumination over the Enhanced world, behind the Global Illumination option (`Utils/GlobalIlluminationSetting.cs`): SDFGI plus SSIL, on or off. `Apply` writes the option onto an Environment from
`Launch/EnhancedLook.cs`'s `ApplyEnvironment` (the launch and a graphics switch) and from `GameSession.FollowGlobalIllumination` (a session build, an Options apply and the lighting lab's box): SDFGI with eight cascades at a 1.5 m finest cell and half vertical
scale, so the cascades span a chapter, sky light read and occlusion on; SSIL at a 20 m radius. While SDFGI stands (`SkyLightLive`) Godot replaces the Environment's flat ambient with the cascades' light, so a roofed surface gets none. The launcher's Environment keeps SDFGI from one session to the next while the session's exit clears `SkyLightLive`, so `FollowGlobalIllumination` applies again whenever either disagrees with the word.
The zone apply therefore writes two emission globals: `csky_gi_ambient_fill`, the zone's flat ambient times the tune's `ambient_floor`, which the world-lit arm, the flat sea sheet and the wave ocean add back, and `csky_gi_self_lit`, the tune's `self_lit_emission`,
at which the self-lit (`lighting: false`) arm hands SDFGI its own colour. An unshaded EMISSION reaches only the voxels, never the screen, and a change reaches them only when SDFGI re-voxelises.
Both globals are zero otherwise. It also writes the tune's `sdfgi_energy` into `Energy`, which a later `Apply` takes too. Off, or on the faithful path, every field takes a fresh
Environment's value. Read `Session/World/VolumetricClouds.cs` next, the cloud option it stands beside.

## src/Effects/InteriorFill.cs
The Enhanced-only work lamps inside C1's `hangar_3`, the hangar CM07's pilot takes the Bloodhawk from (#371). The data authors no lamp there, and
under SDFGI the roofed shell `g306` admits no sky light, so the interior drew nearly black; with GI off the Environment's flat ambient already
lights it as the original does. `Build` finds `hangar_3` in the built world and hangs a 3 × 4 grid of shadowed `SpotLight3D`s in its frame,
50 m up under the main hall's roof and pointing down, at `WorldLights.OmniAttenuation`. The grid is read off `g306`'s cross-section, not
`h3_interior`'s box, which reaches out over the low glass annex to x 177. Pointing down keeps the light off the roof gaps and the glass, whose
transparent surfaces cast no shadow; a cull mask cannot, since the floor is the chapter's shared terrain tile. Both the light and its shadow fade
from 1,900 m, because Godot's own shadow fade defaults to 50 m. `GameSession` builds them with the world and `Follow`s a live graphics switch;
the faithful path hides them. The `hangar-interior-lamps` suite pins the build, placement, aim and switch.

## src/Effects/CloudShadowChapters.cs
The shipped per-chapter cloud shadow tunes, `CSVM/data/cloud_shadows.json`, read through `res://` at each session's
`BuildCloudShadow`: one object per chapter with `darkness`, `ambient`, `size`, `coverage`, `softness`, `speed`,
`heading`, and the volumetric clouds' `head_taper`, `deck_sun` and `deck_ambient`. A missing chapter or field takes the constants; a bad field is a warning, a value out of range is held inside it.
A chapter whose sky is clear holds darkness and ambient 0, which draws no shadow.
An entry's sparse `clouds` block applies over it while Volumetric Clouds stands on (`For(chapter, clouds)`), so tuning under
the clouds leaves the clouds-off look alone. `WithEntry` writes one chapter's entry, or only its `clouds` block as the
fields that differ from the entry, for the cloud lab; it keeps every other key in place and refuses a file it cannot
read. An entry's `look` block holds the volumetric clouds' look options that differ from their weather preset, by the slab shader's uniform names (`Look`, `WithLook`, `SaveLook`); `Session/World/VolumetricClouds.cs` applies it over the preset. An entry's `bubbles` list names the world structures those clouds leave a bubble of clear air round (`Bubbles`). `SourceTreePath` is null in an exported build. `CloudShadowChaptersTests`.

## src/Effects/TerrainShadowRaster.cs
The bake's compute, with no engine object touched: the ground triangles' plane heights at the texel centres (`Cell`, 4 m
unless `--terrain-shadow-cell=` says otherwise; the
highest kept), then one sweep along the sun's azimuth that carries the higher of each texel's ground and line forward,
dropping the sun's slope per step, with the horizontal distance to the ground that set it. A fragment below the line is
in terrain shadow; `Lit` is the ramp over the penumbra the shader spells too. The floats are identical for any band count.
`TerrainShadowRasterTests` hold the wall's exact line and distance, the oblique azimuth, the lit and shaded ramp.

## src/Effects/OceanMovers.cs
The rule for the boats an animation carries across the sea, with no engine object touched. A mover is the target
of a played OBJECT_MOTION_FROM_TO with a translate channel, an SI script or an OBJECT_TRANSLATE_STATE; reset
states, spins and ballistic debris are not. `GameSession.AnimatedMovers` asks `AnimRuntime.TargetsOf` for the
nodes `MovingEvents` moves, resolved by the dispatch's own rule. `OceanMask`'s walk judges each: a hull has its origin within 3 m of
sea level over the world's own sea-level water and meshes within 2 m of it; one hidden at the bake is judged by
`Ocean` once it shows. `Nearest` picks the zones when more hulls float than there are slots. `OceanMoversTests`.

## src/Effects/Lightning.cs
A storm's lightning, engine-free: strikes on a seeded timer at the weather record's `lightning` rate (strikes a minute), at uneven gaps round the mean. A strike holds one to `MaxFlashes` flashes, each within `FollowSeconds` of the one before and beside it, so they overlap. `Step` advances its clock and returns the `Flash` that began in the step (its start on that clock, strength, bearing and distance from the eye, length, and whether it follows another), `Last` holds it, `LightOf` is a lit flash's light now and `Intensity` the brightest one's: each stroke a smooth rise over `RiseSeconds` and an exponential decay, the first followed by one or two weaker flickers. It damages nothing.
`Bolt` is a flash's shape, a function of the flash alone, so it draws nothing from the flash's stream: a jagged main channel from the origin down the drop handed in, then two to four forks and their twigs that end in the air, every point within `BoltSpread` of the drop from the vertical.
The limits that keep it soft are its constants: `PeakCap`, `RiseSeconds` and `MaxStrokes`. A calm `Step` (Reduce Flashing) strikes single flashes at half the rate, at least `MinGapSeconds` apart. `Session/World/WeatherRig.cs` builds one per session off `Utils/Rng.cs`'s `Lightning` stream while the flown kind names a rate, and lights the air, the ground, the clouds and the dome by it. Read `LightningBolt.cs` next. `LightningTests`.

## src/Effects/WeatherSound.cs
What a weather kind sounds like, engine-free: `RainLevel` and `WindLevel` map the record's `rain` and `wind` to the loops' levels (no wind loop at or under `WindQuiet`, rain's 2), `RainAt` fades the rain out through the band the rain field fades through, and `WindAt` lowers a sandstorm's wind to `DustFloor` over its dust layer's top; the world's wind is the same at every height, so a storm's is too. `ClapAt` is a flash's time plus its distance over `SpeedOfSound`, `ClapLevel` its strength over the root of its distance, and `ClapPick` picks a clap from the flash's own bits, so nothing is drawn from a stream. Every level is a TUNE constant. `Session/World/WeatherAudio.cs` plays it; the suite is `weather-sound`.

## src/Effects/LightningBolt.cs
The drawn bolt of one lightning flash, a plain `MeshInstance3D` with no script: `Build` turns `Lightning.Bolt`'s channels into ribbons the shader turns toward each view, a hot core in a soft glow along every channel and a wide faint halo along every fourth point of it, and `Light` sets the flash's light and the forks' share of it.
The shader is unlit and additive in both graphics modes and needs no bloom. The core keeps a pixel's width at any distance. The bolt fades with the view's fog range out to `SightScale` times its far end, over its top 120 m into the cloud, and for an eye climbing through the deck's band; the Enhanced text also dims each vertex by the volumetric clouds (`csky_pc_veil_at`).
It draws among the puffers (`EmitterRenderer.cs`'s `DrawPriority`), is depth-tested and writes no depth, and collides with nothing. `Session/World/WeatherRig.cs` builds one per flash in sight and frees it as the flash ends, and hangs a dark one from the first frame on, so the shader compiles behind the load screen.

## src/Effects/Precipitation.cs
Rain and snow from `weather.json`'s precipitation block (`WeatherState.PrecipData`): ONE MultiMesh
whose shader derives each quad's position from a per-instance seed, `csky_time` and
`CAMERA_POSITION_WORLD`, wrapped into a camera-centred box, so the field costs no per-frame CPU.
SNOW flutters as flakes; RAIN, a mission's own or a weather kind's, streaks along the data's world fall velocity. A sandstorm's grit
streaks along its motion past the eye instead (`Follow`, fed the first rig's sky anchor by `WeatherRig.Tick`), up to `MaxStretch` times as long, so from a moving cockpit it streams from ahead and swings with a turn. The sprites are
procedural (`MakeFlakeTexture`/`MakeStreakTexture`), the original having drawn untextured
primitives no archive carries. Under the stereo path a flake faces the eye with world up
(`Mech3/Scene/StereoFacing.cs`). The field draws at `DrawPriority`: 0, among the world's transparents, or `Display/HeadLockedQuads.cs`'s `RainOverSlabPriority` while `Session/World/VolumetricClouds.cs`'s slab stands, after the slab and the puffers over it, since the slab reads opaque depth alone and would otherwise paint the cloud over the rain in front of it. A field takes a change on its next frame. `Create`'s `fogLight` colours a field by the view's fog colour times that factor in place of the block's unlit `COLOR` (`CodeFor`'s `fogLit` text), so the streaks dim with the zone and lift with a lightning flash; `WeatherRig` passes it for a weather kind's laid rain alone, and a mission's own block draws the unlit text. A `Grit` block (`WeatherState.Grit`, a sandstorm's) rides the streak path at a near-level fall velocity in a tighter box, shorter and thinner than rain (`GritBoxHalf`, `GritWidth`, `GritSeconds`), and `CodeFor`'s `grit` text gives each grain its own shade of the fog colour, so dark grains and lit ones both show against the murk. Schema and the data-to-look TUNE mapping: [../formats/weather.md](../formats/weather.md).

## src/Effects/Weather.cs
`WeatherState`, the flown mission's own weather.json as per-zone `ZoneWeather` records: fog colour,
ranges and altitude, the sunlight block resolved into a world light, a sun orientation and its two
uncollapsed colours, the cloud-cover whiteout band, wind, and precipitation, with a biome state's own `CLOUD_LAYER`, `SKY_ZENITH` and `VALLEY_MIST` keys (`Session/World/BiomeSky.cs`). `DefaultDiffuse` and
`DefaultAmbient` are the install's modal day pair, public because both lighting mappings anchor a
zone against them. `ResolveZone` picks the flown zone by name, falling back to the one zone whose
horizon subtree carries meshes where the requested one is empty and this mission also fogs it;
`CameraWeatherState` and `ZoneForState` are the per-frame camera zone `WeatherRig.Tick` publishes;
`SetMoonlit` flags or clears every zone of a moonlit mission (`Session/World/LightingTable.cs`), and `SetNight` marks every zone night or day by the time of a generated biome's own sky, which `WeatherRig.IsNightZone` then reads in place of the fog colour and the moonlit flag. `ApplyOverlay` lays a weather kind's `Overlay` record (`CSVM/data/weather_kinds.json`, factors on whatever sky it covers) over every zone and the wind once per load, and keeps `Kind` and `Overlaid` for the cloud, rain and dust draws. A record with rain on a file authoring no precipitation lays the original's rain block with its `PARTICLES` scaled by the amount (`RainLaid`); `PrecipBand` is then the lowest `RainIntoCloudM` (150 m, the cloud deck's depth) of the biome's `CLOUD_LAYER`, so the rain is drawn and heard up into the deck and not between the heads over it; the layer's top is published as `RainCeiling`. `WeatherCeiling` is the top of the kind laid, below which AI sight is cut: under rain or a storm the top of the laid layer or of a chapter's own `CLOUD_COVER` band over its own rain or snow, and infinite where no band stops the fall; the highest zone's `FogHigh` under a sandstorm; null otherwise. A record's `dust_sight` lays a sandstorm's dust: every zone's fog takes the biome's dust colour (`Dusted`: a night zone takes the dust's hue at no more than its own fog's luminance, so it stays night), `DustLayer` is that zone's overlaid fog band with the sight distance, its top the same `WeatherCeiling`, and a `grit` amount lays `Grit`, a near-level streak block whose count is 100 times the amount and whose drift is the record's `wind`. The record's dimmed and tinted sun is the light inside the layer alone: `Climbed` gives a zone lit between the dusty light and the sky's own for an eye part way out, and `SunThroughDust` is the share of the sun reaching an eye at a height, summed as the shaders sum the dust. The laid block's `WIND_VEL` is the original's times the record's `wind`, and the record's `rain_light` is its streaks' fog-light factor (`Effects/Precipitation.cs`). A file's own block, and its band, are left as authored, so a mission that rains or snows keeps one field under every kind, and no kind adds or moves a `CLOUD_COVER` whiteout band. `Overlay.Over` lays a record's fog range and altitude factors and `Clouded` on a mission's `FOG_STATE`, which `WeatherRig.ApplyFogState` applies before writing the event. A record's `fog_grey` and `fog_dim` grey and dim every zone's fog colour and the `SKY_ZENITH` under its cloud (`Overlay.Clouded`): a day colour is dimmed no lower than `DayFloor` and no colour gets brighter, so no zone changes between day and night. The sky's own colours stay on `ZoneWeather.ClearFog` and `ClearZenith` for an eye over the deck, which `DeckClimb` places. A record's `cover` and `deck` are the cloud cover: `Cloudless` (a cover of 0) draws no cloud and no cloud shadow, and `CloudLookOver` picks the volumetric clouds' preset (`CloudLook`), by the kind laid over the sky, else by the mission's own deck and precipitation. Schema: [../formats/weather.md](../formats/weather.md); runtime: [../org/weather.md](../org/weather.md).

## src/Effects/ViewerSet.cs
The "what do the cameras see" registry, session-owned and bound once after the rigs are built, so
every draw rule needing it shares one registration, single player included. `Cameras` hands back
the raw bound list for a consumer that needs each viewer's own field of view and pane height and
already skips a freed instance; `Positions` and `Poses` are the two derived shapes, the latter
filling a caller-owned buffer for a consumer that republishes the set every frame. It carries
cameras, not the screen-size or view-depth arithmetic, which stays in `ScreenSize`. Its consumers
are the tracer floor, the puffer distance fade, the screen wash and the world-light budget.

## src/Effects/SpeedCue.cs
Loads `cuepuffer1..3` from the chapter's `speed_cue.zrd` and drives exactly one of them through
`Puffer.Emit` at the aircraft pose. Camera altitude selects the authored 30/15/8/15 m density bands;
within 50 m AGL none emits, while the script's empty branch above 1500 m keeps the current
selection. `LateralSpreadFor` is the one aspect-dependent term in the effect, a remake rule widening
the selected emitter's lateral spawn half-width by the pane's aspect over the authored 4:3. At a biome's night, over a day chapter's data, each wisp takes `NightAlpha` of its authored opacity, C1B's share of C3's. `Puffer.SpeedCueSizeScale` draws every cue at 0.7 of its authored size. One
instance is built per player, its renderers stamped onto that rig's visual layer, and it shares the
session `EffectAmbience`, so the fade and the wind apply. `Reset` hard-clears all three on crash or
respawn, and `Dispose` removes every puffer node when roster assembly is rolled back.

## src/Effects/WindStreaks.cs
Remake-only wind streaks, a layer OVER the authored speed cue (`SpeedCue.cs`) rather than a
replacement: one MultiMesh of thin procedural quads in a camera-centred wrap box on
`Precipitation`'s pattern, aligned to the aircraft's world velocity, with the same near and rim
fades. `Create` returns null unless `GraphicsMode.Enhanced` and the `graphics.windStreaks` config key is on (it ships off); `HumanFlightAdapter` gives each player
pane its own, `FlightController` drives it, and a live switch takes it out of the tree and back. `Update` is the whole law: opacity zero below a
cruise fraction of `PlaneStats.FdSpeed`, rising with the speed fraction plus a term on
`FlightModel.LoadFactorDemand`, length growing with airspeed, and the drift accumulated on the CPU
rather than off a clock, since the rate changes with airspeed. Every constant is TUNE.

## src/Effects/AirBlasts.cs
Remake-only drawing of the planes' and the weapons' effects, built only under `GraphicsMode.Enhanced`: sprite fire (`Mech3/GeneratedEffects.cs`) inside baked smoke
(`BakedSmoke.cs`). It has three ways in. An `AirDeath` wraps the emitter factory of every crash rig and takes that rig's fireball, smoke ball and splash calls through
`AnimRuntime.TakesCall`. From the first of them to the next respawn it also takes the trails of the wreck and its pieces. Before that the plane is only damaged, and burns
from a puffer of the same name. The own ship's definition calls no fireball: it burns until its pilot is out, and the blast comes with its break-up. `Weapon` takes a
weapon's call of the same shared names (`EffectCatalogue.IsWeaponBlast` tells a weapon's caller from a building's). `Lend` hands a `Puffer` ours to run in its place
(`Effects/RedrawnPuffers.cs`) for as long as the data runs it, and `Return` pools them. With no `AirBlasts` standing the data draws everything, so a live switch needs no work per
plane. The smoke of one death is one draw list, sorted back to front for the first pane. Reduce Flashing leaves out the first flash. Its dice are `Rng.AirBlast`, so no other
effect's draws move. The buildings' effects are not drawn here.

## src/Effects/RedrawnPuffers.cs
The Enhanced table of the planes' and the weapons' puffers. `Redrawn` lists their definitions by name, and `For` returns what is drawn in place of one state: our flame sprites for its
fire, the baked smoke for its smoke, both for a series that burns out into smoke, null where the data's stays. Where a puffer emits, how it moves and the colours it ages through stay the data's, so a
rocket's trail tells its type. A definition a building shares is not in the table. Read `Effects/AirBlasts.cs` next.

## src/Effects/BakedSmoke.cs
The smoke flipbook of `data/air_blast`, which `bake.py` there simulates and writes: three takes, light from six sides, heat, and motion vectors between frames. `BakedSmoke` is one
`MultiMesh` of puffs (`Put`, `Show`), and `BakedSmokeRenderer` is `Puffer`'s seam onto it, for a state with `PufferState.BakedFrom`. The shader lights a puff at the level the zone's ground
takes (`csky_vegetation_sun`), with half the authored light's colour. The cloud band's gate is read puff by puff, because a trail can fall through it. A small puff thins from further off
than a wide one, so a rocket's trail does not hide what its pilot aims at. Read `AirBlasts.cs` next.

## src/Effects/WaterSplash.cs
The splash of a plane or a torpedo under Enhanced: the spray and mist of `GeneratedEffects.Splash`, and a box of foam that spreads and thins. The box paints the surface it finds in the depth
picture, so the foam lies on the wave ocean. `AirBlasts` pools and steps it. The guns', the rockets' and the buildings' splashes stay the data's.

## src/Effects/BlastWave.cs
The pressure wave of a high-explosive rocket under Enhanced, in place of `call_he_ring` and `call_he_ring1`, of a torpedo, in place of `call_car_ring`, of an armour-piercing rocket (`call_cracks`) and of a sonic burst (`ring_up1` to `ring_down1`, three waves one after the other), the last two glowing in their ring's colour. One mesh ball whose shader works out where each eye ray passes through the skin, so
the rim has no polygon edges, an eye inside sees it, and the depth picture cuts it softly where it meets the ground. The skin bends the screen picture, carries mist lit as the baked smoke is, and
paints dust on what it runs over, or white spray where the caller says it stands on water. It sorts behind the fire and the smoke, because the screen picture holds neither. `AirBlasts` pools and steps it, starts it at the call of the ring it stands in for, and holds the reach of each. The armour-piercing call runs on in the data, because its end puts the burst's smoke and light out, so `AirBlasts` hides that ring's mesh on the effect stage instead. While the volumetric clouds stand the wave draws after them, veiled as a puff is, and does not bend the picture where a cloud lies behind, because that picture holds no clouds.

## src/Effects/GunfireLook.cs
What a gun's shot looks like under Enhanced: the meshes and shaders of the tracer's streak, its tip, the muzzle flash and the smoke, by kind of ammunition, and `Tracer`, the streak's sizes. `Flight/Weapons/Projectile.cs` places them and wears them in place of the data's sprites when `Standing` says so, read every frame, so both graphics modes and `Utils/BrightTracersSetting.cs` switch live. A streak ends in a thread of smoke, takes no fog and never gets thinner than a pixel and a half. The bright tracer is wider and longer, and `TracerShape` caps its width in metres, so that a stream of far rounds does not hide the plane they fly at. Every size and colour is TUNE. Read `Flight/Weapons/GunBarrel.cs` next.

## src/Effects/HeatShimmer.cs
Remake-only heat shimmer over a fireball, built only under `GraphicsMode.Enhanced` and only where
`WorldEffectsFactory.RegisterHeatShimmer` decides: one billboard quad per burst from a fixed pool,
all of them in ONE MultiMesh, so every live burst shares one draw and one colour-buffer copy. The
quad samples `hint_screen_texture` at a `csky_time`-driven noise offset scaled by a radial mask and
by the fireball's own liveness, and writes it back with no gain, so it lifts no pixel over the glow
bar. That copy is taken before the transparent pass and holds no fire or smoke, which is why the
quad stands clear above the flame. `Spawn` recycles the oldest slot at the cap, `Step` retires a
quad the frame its liveness goes false, and every size, lift, decay and amplitude constant is TUNE. Under the stereo path the quad stands in `Mech3/Scene/StereoFacing.cs`'s basis rather than the view's.

## src/Effects/HullMarks.cs
Remake-only marks on a zeppelin's hull, in both graphics modes: a tear in canvas, a hole in a solid part, larger for a shell. Each struck part carries
one `MultiMesh` under its own node, at most `MarksPerPart` marks on at most `MaxParts` parts, the oldest reused. So a mark flies, burns, falls and hides with its
part. A hull nobody has struck carries no list; a struck part costs one draw. A mark is a box whose shader reads the depth buffer and lays the shape on the surface it finds inside: the drawn canvas
stands up to 5 m outside a class hull's collision shape. It multiplies the lit picture, since a `Decal` reaches lit materials alone and Original's hulls are
unlit. The shapes are procedural, filtered to the pixel for the far view. The list sorts at `MultiMeshEmitterRenderer.DrawPriority` half a metre nearer than its part, after a logo on the
same canvas and before nearer smoke. A hit inside a standing mark widens it. `Session/World/HullHits.cs` decides what is marked. Every size and brightness is TUNE.

## src/Effects/HullHitSounds.cs
The sound of a hit on a zeppelin, over the original's own `snd_grnd_bullet` thud: a rip on canvas, a clank on a solid part, a dull knock where the hit cost
nothing, at most one of each per `Spacing` of sim time, on `Voices` players that take turns through `Mech3/Scene/WorldSounds.cs`'s `PlayOn`, a hit out of earshot taking none. The clank is
`snd_metalbang` from its loud half, pitched up. The rip and the knock are synthesised once: the original ships no cloth sound, and its thud lies under
a hull's engines ([../formats/sounds.md](../formats/sounds.md#hits-on-a-zeppelin)).

## src/Effects/ScorchField.cs
Remake-only scorch marks, a layer OVER the crater carve (`Mech3/Scene/CraterField.cs`) and never instead
of it: a capped pool of `Decal` nodes sharing one procedural radial burn texture built on first use,
projected along the struck surface normal and faded out over their own life. `Create` returns null
unless `GraphicsMode.Enhanced`, so the faithful build holds no pool, no node and no texture.
`ProjectileStage.RegisterScorch` is the one decision point (a bowl was carved, or the impact played one
of `EffectCatalogue`'s fireballs); `Flight/Projectile.ScorchSink` is the hook and skips water. Size
comes from the weapon's crater radius. Every size, darkness and life constant is TUNE.
