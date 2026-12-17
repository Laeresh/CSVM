# Weapon effect readers and projectile prototypes

Part of the [format documentation](README.md). This page maps the `FIRE`, `FLYOUT`, and `IMPACT`
bindings in [weapons.md](weapons.md) to their effect readers or GameZ node prototypes. Effect
readers are named animations; prototypes are model roots instantiated at a firepoint or impact.

## Contents

- [Muzzle flashes](#muzzle-flashes)
- [Bullet impacts](#bullet-impacts)
- [Ordnance effects and projectile prototypes](weapon-effects/ordnance.md)
- [Muzzle and tracer textures](#muzzle-and-tracer-textures)
- [Unresolved bindings](#unresolved-bindings)
## Muzzle flashes

`FIRE`'s `ANIMATION` slot names one of these. All are `ON_CALL`, `EXECUTION_PRIORITY 6`, and
toggle a gamez node of the same name active for one frame:

| Animation | Bound by | What |
|---|---|---|
| `muzzle_burst_slug` / `_dum` / `_ap` / `_mag` | the four ammo types (`wep_X0`–`X3`) | LOD-gated `CALL_ANIMATION muzzleburst_effects AT_NODE` (offset 0, −0.2, −1.0), then a random `mb_spinflame` roll (30° / 80° / 140°) |
| `muzzle_burst` | the base guns / turret guns | the fuller flash: ejects `gunshell`, runs the `muzzlepuffer` `PUFFER_STATE` (smoke101–103, 0.05 s interval), and picks 1st- vs 3rd-person muzzle lights (`muzzle_lt`, `bigmuzzle_lt`) by `PLAYER_1ST_PERSON` |
| `muzzle_burst2` | the heavy mounts | a larger flash with `muzzle_lt2` (range up to 16 m) |

The flash animation and the flash *node* share a name; the reader animates the prototype node
listed under [Projectile prototypes](#ordnance-effects-and-projectile-prototypes).

**Only the secondaries carry a forward offset.** The flash node itself (`muzzle_burst_slug` and its
`mb_spinflame` child) is toggled active at the firing node with no displacement, while the
`CALL_ANIMATION muzzleburst_effects` above carries `AT_NODE` (0, −0.2, −1.0), so the casing, the
`muzzlepuffer` smoke and every muzzle light sit **1 m ahead of the gun and 0.2 m below it**. Inside
`muzzleburst_effects` the `3rdperson_lts` light is `AT_NODE muzzle_burst` (0, 0, 0), i.e. at that
displaced root, and the `1stperson_lts` pair a further (±11, −1, −5) from it.

### Engine wiring (M3), casing, muzzle smoke, muzzle light

`ProjectilePool` renders `muzzle_burst`'s three secondaries per gun shot, each from the def's own
values, none through a shared `gunshell` anchor (whose `RUN_TIME 2` under `CallAnimation`'s
already-live gate would drop every ejection but one per 2 s window):

- **Casing**, a pooled instance of the `gunshell` gamez subtree (the `g1` child carries the
  mesh) per shot, flying the gunshell def's `OBJECT_MOTION` verbatim under `MotionRuntime`'s
  semantics: `TRANSLATION_RANGE` xz `[10,−10]` / y `[−75,−85]` as distances travelled over
  `RUN_TIME 2` (random azimuth, `GRAVITY −3` folded), and `FORWARD_ROTATION TIME 20.94` rad/s
  (1200°/s) as a **rate**, turned about the launch's own horizontal perpendicular, whose length at
  gunshell's −75…−85° of elevation is 0.06–0.17, so the casing turns at 1.3–3.6 rad/s.
- **Muzzle smoke**, the `muzzlepuffer` values (aft 20 m/s in the muzzle frame, ±0.8 random,
  size 0.3–0.6 m, life 0.1–0.2 s, deviation 0.05 m, `smoke101`) as oriented sprites on the
  pool's sprite path; the per-shot count glosses the authored 0.05 s × 0.3 s emission window.
- **Muzzle light**, one per shot from the `3rdperson_lts` 3-way `RANDOM_WEIGHT` variants, each a
  near/far pair taken whole (1/2, 1.25/3.25 and 2/3.75 m; colours (0.88, 0.78, 0.36) and twice
  (0.93, 0.78, 0.36)). A `LIGHT_STATE` `RANGE` is a falloff, so the far value is never rolled
  inside the pair. The def deactivates it on the next event tick, so it lives one drawn frame. It
  is a per-vertex point light with no N·L, the original's term (`docs/org/vertexLighting.md` "Point
  lights"), never a Godot omni while a point set is bound: an omni's N·L leaves a plane whose guns
  sit behind edge-on surfaces unlit, the Warhawk's wing-leading-edge guns being the measured case.
  In original mode it joins the session's `WorldLights` set. In Enhanced mode it joins the pool's
  own `WorldLights.ForAircraft` set, which only the Enhanced aircraft arm reads, as emission, since
  the world set's lamps already reach a plane there as omnis. That arm scales the emission by
  `SceneBuilder.AircraftMuzzleGain` (6): at the original's strength a one-frame flash is lost
  against Enhanced's sunlight, and a 20x capture lit the cowl plainly. Guns that sit about 1.2 m or more
  clear of the hull (the Peacemaker's 40, the Kestrel's and Hellhound's nose guns) light little of
  their own aircraft in either model, as in the original. A pool with no set bound falls back to
  an omni.
  The `PLAYER_1ST_PERSON` branch is the `bigmuzzle_lt`/`muzzle_lt` pair at `AT_NODE` (±11, −1, −5)
  (near/far 13.5/21.25 and 12.9/18.25 m, colours (0.88, 0.78, 0.36) and (0.93, 0.78, 0.36), no
  ambient or diffuse so the scalar is 1), lit while a pilot holds a first-person view. In original
  mode that pair is not an omni: it joins the session's `WorldLights` set as the per-vertex point
  term (`docs/org/vertexLighting.md` "Point lights") for the one drawn frame of its first commit,
  which is what lights the unshaded cockpit interior through `light_origin`. An omni reaches nothing
  there. Enhanced mode, and a pool with no set bound (the empty stage), keep the omni pair.
  Every one of them is **anchored to the firing muzzle node** and re-placed on that node's drawn
  pose each frame, the way the flash quads are: a light left at the world point it was lit at ends
  a frame of travel astern of the muzzle, ~1.7 m at 100 m/s over the two frames it lives. The pool
  draws at a `ProcessPriority` above every flight rig's so that the pose it reads off the anchor is
  the one this frame's interpolation wrote, not the previous frame's (`docs/verification.md`
  INSTR-86).
  All three secondaries spawn at the authored (0, −0.2, −1.0) displacement of the effects root
  above, taken in the muzzle node's own frame, and the first-person pair's (±11, −1, −5) composes
  on top of it, so those two lights sit at (±11, −1.2, −6) from the gun.

The **white puff cluster** the retail captures show riding each ejected casing matches **no
shipped effect def** (only `muzzle_burst` references `gunshell`, and the `gunshell` def carries
no puffer), the "cluster" in the captures is the muzzlepuffer's own smoke misread as a casing
effect.
(`BL-261`): the casing now flies bare and the muzzlepuffer plays at its authored 6-puffs/0.3 s
window instead.

## Bullet impacts

`IMPACT`'s `default` `ANIMATION` for a gun names a `<caliber><ammo>_gunhit`, `3040` (30/40-cal),
`5060` (50/60-cal) or `70`, crossed with `slug` / `dum` / `ap` / `mag`, i.e. the same
caliber×ammo axis as the weapon matrix. Each is one `ON_CALL` def whose `ANIMATION_NAME` is the
bound name (`3040slug_gunhit`, …) and whose body is distance-gated:

- **`PLAYER_RANGE 500`** gates a `PUFFER_STATE`, one per ammo family: `blacksmokepuffer` for
  **slug** (`smoke101`–`103`, black→clear, **`TIME_INTERVAL` 1.1 s**, one puff per hit, not a
  plume), `whitehotpuffer` for **ap**/**dum** (`magnesiumtip`), `firepuffer` + `whitehotpuffer` for
  **mag** (`fire_f01`–`04`). Beyond 500 m the impact is silent visual-wise.
- **`PLAYER_RANGE 200`** adds flung debris via ballistic `OBJECT_MOTION` (`bit1`/`bit2`/`bit3`/
  `chunk`, `RUN_TIME` 1–4 s). Four bodies fly, but only one is visible: `chunk` has one 4-vertex
  quad, while `bit1`–`bit3` carry **0 vertices and 0 polygons** in this install (measured C1/C2)
  and each renders as **one 1-pixel, near-black point**. That matches the original :
  `OriginalScreenshots/Videos/70 DD Dirt.mp4` shows a 70-slug dirt hit producing only the `chunk`
  and one faint black `blacksmokepuffer` puff.
  ⚠ **They draw a point, not nothing** (decoded, `BL-313`). Models 24–26 carry
  `lights: 1` with a non-null light array, and both draw functions gate the light block on the light
  **count** alone, not on vertices or polygons, software `FUN_005524d0` at `00552be2`, D3D
  `FUN_00554550` at `005445f1`, the latter ending in `DrawPrimitive(D3DPT_POINTLIST, …)` via
  `FUN_005a5800`. The record decodes to size field 0 (point size 1 px, `size × 0.02 + 1.0`,
  constants set in `FUN_0054d9c0`), colour word `0x020B` unpacked by `FUN_0059e0e0` to R=0 G=16 B=11
  of 255, and one position at the node origin. There is no sprite, billboard or texture-quad
  substitution anywhere in either draw function.
  ⚠ **RETRACTED (`BL-313`):** this line used to read *"the debris art is the `bit01`–
  `bit04` textures every chapter archive ships"*, i.e. the zero-vertex nodes were taken as
  pointers to those textures. The binary refutes it outright: no string `bit01`–`bit04` or
  `bit1`–`bit3` exists in `crimson.exe`, neither draw function resolves anything by name, and no
  polygon of any of C1's 2,237 models uses materials 19–22 (the four `bit0N` textures). Their only
  consumer is `zep_skin_fire3`/`zepskinfire_3`, which names `bit01` in its own data ([gamez.md](gamez.md)).
- **`PLAYER_RANGE 1000` + `ANIMATION_LOD HIGH`** randomly flashes a short `gunhit_lt` light.

Puffer definitions are shared with [effects.md](effects.md); the range gates are the reason a
distant hit shows nothing.

⚠ **Only the ap/dum/mag defs stop their own emitter, the three `*slug_gunhit` defs ship no
`ACTIVE_STATE 0` at all.** Measured across all 12 defs (C1 `cam_anim`): ap and dum turn
`whitehotpuffer` off at `EVENT_OFFSET` **+0.1 s**, mag turns both of its puffers off at **+0.3 s**,
and slug, the **stock ammo on every gun weapon** (`wep_00`–`wep_03`, `30`–`70slug`, `MPTUR`,
`TURRET`), never turns `blacksmokepuffer` off. So "the gunhit smoke has no stop" is true of the
common case and false of three quarters of the family; a reader that generalises from either half
gets the other one wrong. The slug def's only other authored bound is its debris `OBJECT_MOTION`
`RUN_TIME` (1–2 s), which does not gate emission.

⚠ **A gun's `buildings` entry is not a `gunhit`, but almost nothing is `buildings`.** Every gun but
`wep_02` (50slug, `ANIMATION large_fireball`) routes `buildings` → `bld_damage.flt`, which no install
file defines, so the original leaves the row empty and a round on that surface draws and sounds
nothing of its own. The surface is the struck material's `soil` byte, not what the geometry looks
like ([../org/weaponImpact.md](../org/weaponImpact.md)), and in the shipped data id 11 is reached
only by C1's four `aphagar0N` materials (72 colliders), on the small destructible airport
buildings, whose `aphagar03` faces are `Default` and play the gunhit. **Hollywood's film-lot buildings and C1's zeppelin hangar are `soil` `Default`**, so
strafing them plays the authored `<caliber><ammo>_gunhit` exactly as a dirt hit does, which is the
debris `30 Slu building.mp4` shows on the zeppelin hangar. Verify gun-impact work by strafing
**dirt, a C2 wall or the zeppelin hangar**; the `aphngr` sheds' soil-11 faces are the one place a
gun round shows nothing.

### Engine wiring (M3)

On a projectile impact `ProjectilePool` plays the struck surface's `IMPACT` sound and, for the
effect **animation**, splits by what the bound name resolves to:

- **A gamez model prototype** (the name IS a `nodes.json` root) → the model is instanced at the
  hit point. In practice this is the **water splash**: `splash1.flt` (guns) and
  `bsplsh.flt` (HE) each instance 2 meshes (`splash1_base`/`splash1_splash`, …), verified on
  C1B/C2B. Since A2 the instance also **plays its authored def** (below) instead of standing
  statically for 0.4 s.
- **A reader/control def** (`3040slug_gunhit`, `he_ground_effect`, `large_fireball`) or an
  **undefined** name (`bld_damage.flt`, …) names no root, so nothing instances and a stand-in
  spark shows. The authored **puffer/particle** half of these (the `blacksmokepuffer` smoke, the
  fireball puffs) does **not** render at runtime in flight: the puffer factory + `TextureArchive`
  are torn down after the world build (`KeepArchivesOpen` is lab-only), so a runtime `PUFFER_STATE`
  builds nothing. Rendering them needs a dedicated world-effects runtime that keeps textures open
  and relocates the effect templates onto the hit point, the same machinery the per-player crash
  runtime already proves (`BuildFlightCrashRuntime`) and that **destruction effects** share,
  so the impact-puffer wiring folds into D32. The per-class stand-ins these names fall to:
  dirt → the single spark, i.e. no arm of its own (the tumbling chips on the `bit01–04` textures
  were **deleted, `BL-313`**, see the `PLAYER_RANGE 200` note above; ground still
  resolves to a non-`None` stand-in because the world-effects sink is gated on it); a gun round on
  `buildings`(11) whose bound name reaches neither a gamez root nor the world-effects runtime →
  nothing, as in the original, whose parse leaves `bld_damage.flt`'s slot null (see the
  unresolved-names table). A name the runtime **does** carry, which on `buildings` means only
  `wep_02`'s `large_fireball`, renders.

### Water splash defs, `splash1.zrd.json` / `bsplsh.zrd.json`

The two water-hit models each ship an `ON_CALL` def of the same name with an identical shape:
activate → opacity 0→1 over 0.05 s, hold, then 1→0 over 1.0 s starting at 0.05 + `EVENT_OFFSET`
0.95 = **1.0 s** (`OBJECT_OPACITY_FROM_TO` targets the model ROOT `splash1.flt`/`bsplsh.flt`, i.e.
base disc AND column together, not the column alone); the `*_base` disc scales xz 1→2 over 0.2 s
(`OBJECT_MOTION_FROM_TO`), then 2→1.8 over 1 s from `EVENT_OFFSET` 0.8; the `*_splash` column runs
`OBJECT_MOTION SCALE [1,100,1, 0,-100,0]` over `RUN_TIME 2`, under MotionRuntime's decode
(`scale = initial + delta·u`) the column **starts at ×100 Y and collapses to 0 over 2 s**, plus an
`OBJECT_CYCLE_TEXTURE` reset on the column (the `splash01/02/03` flipbook, 3 frames @4 fps per the
gamez `cycle` block). The models are authored `lighting: false`, `fog: false` (self-lit, the
retail captures show white splashes at night) with full-white vertex colors. Geometry is tiny:
`splash1_splash` is a **5 cm × 1.4 cm** quad (`Facade` SphericalY, camera-Y-billboarded), the
base disc 24 cm across.

**Engine wiring.** `ProjectilePool` drives the scale curves procedurally on each per-hit
instance (`AdvanceSplash`, values verbatim; per-hit instances rather than def playback so 8
rounds/s give concurrent walking splashes) and honours `lighting/fog: false` with unshaded
override materials (the shared world materials multiply mission SUNLIGHT in). C6 (`BL-265`) adds
the fade and the flipbook. The fade drives each instance's own `csky_opacity` through a
per-instance translucent twin installed as a surface override (`EnsureSplashFade`, reusing
`SceneBuilder.FadeShaderFor`, the same derivation `AnimRuntime`'s opacity-twin path uses, applied
locally since these are transient per-hit instances, not persistent world nodes), never editing
the shared cached material in place, since concurrent splashes reuse it. The flipbook reuses
`TextureCycler`'s frame-swap machinery (`EnsureSplashFlipbook`), registered manually the first time
each splash's built material is seen: it cannot rely on `SceneBuilder`'s automatic per-polygon
registration because the gun splash's own `splash1_splash` polygon binds to a non-cycling sibling
material carrying the identical `splash01.tif` texture (confirmed against C1B's own `materials.json`,
material 136, texture 131, `cycle: null`, vs. the cycling material 135 at the same texture index;
`bsplsh_splash`'s polygon binds directly to 135, so its automatic registration already worked). Once
registered a flipbook runs globally and continuously like every other world cycle, not reset per
hit, concurrent splashes share one synced frame. The column's **width** plays at 8×
(`SplashColumnWidthScale`), with the fades in: the authored
quad is 5 cm wide, sub-pixel past ~30 m, while the reference ticks measure ~0.35 m, which 8×
matches. The authored 1× stays reachable, same `static readonly` pattern as A3's
`MuzzleFlashCount`.

### Engine wiring (M3), the world-effects runtime

That dedicated runtime is now built (`WorldEffectsFactory.BuildWorldEffectsRuntime`): one per session, a
world-scoped `AnimRuntime` bound to the closure of every impact/destruction effect name, over a
stage of their gamez template roots (`gunhit`, `flame_ball_01`, `he_ring`, …), each root hidden
until an effect plays on it, with a
live puffer factory (the session textures stay open for the crash runtime already).
`PlayEffectAt(name, worldPoint)` relocates the effect's template root onto the point and starts the
def, its puffers ride that root and parent at world level, so they render. Two callers:

- **Weapon impact** → `ProjectilePool.EffectSink`. The rocket ground/building bursts
  (`large_fireball`, `he_ground_effect`, `ap_ground_effect`, `flak_effect`, …) render their smoke/
  fire at the hit, and since C8 so do gun rounds, under two bounds the ordnance path does not need:
  a **0.3 s instance TTL** (`ProjectilePool.GunEffectTtl`, passed through `PlayEffectAt`) and a
  **0.1 s per-effect-name throttle** (`GunEffectInterval`, one name per firing group). The TTL is
  the family's own longest authored stop, and it is what bounds the slug defs, which ship none; it
  sits below `blacksmokepuffer`'s 1.1 s `TIME_INTERVAL`, so a hit is one puff. The throttle exists
  because the templates are shared and relocated (`BL-225`): two plays inside one emission window
  only move a single emitter.
- **Destructible death** → the world runtime's `ExternalEffect` routes a death sequence's
  `CALL_ANIMATION` of a curated effect (`large_30sec_fire`, `great_balls_of_fire`, …) here.

`--effects-test` is the headless verify: it plays each of the 33 bound names at the camera point and
reports which resolve and which actually **build a puffer** (`verification.md` WORLD-12, a started
def whose factory/textures are absent renders nothing). Deterministic (seeded, `StopAll` between
names): **30 build a puffer**, including all 12 `*_gunhit` variants, the three `mag` ones with two
each; the remaining 3 (`flash_effect`, `rear_flash_effect`,
`biggun_flying_parts`) are point-light / model-only effects with no particles of their own.
A `PUFFER_STATE` whose `AT_NODE` is `INPUT_NODE`/`MAIN_ROOT_NODE` emits on the effect's own
relocated root (the sentinel = "the node this def was invoked on"; see
[anim-definitions.md](anim-definitions.md)).

**The staged set must be the closure's WHOLE anchor-root set** (the retired `analysis/effect-anchor-roots/`,
`git show analysis-archive:analysis/effect-anchor-roots/FINDINGS.md`).
A definition anchors on the gamez node its `NAME` names, so a root the stage omits leaves every def
anchored on it unanchored, it plays nothing, silently. Staging only 19 of the 28 roots the rocket
IMPACT closure needs cost the per-type explosion rings below, all four smoke-trail columns
(`ap_trails`/`he_trails`/`flak_trails`/`carnage_trails`), the sonic puff clusters and the torpedo
ripple; `--effects-test` reported it only as `PufferState(no host node)×20`.

### The HE rocket's dirt burst CONTAINS its building burst, they are not alternatives

`BL-019` reported that an HE rocket (`wep_06`/`wep_24` BOOM, the stock rocket on all 11 planes)
gives "identical fireball puffs" on a building and on dirt, on the belief that the original pairs
`large_fireball` (buildings) against a light flash with no puff (dirt). **The data says the
opposite, and the shared fireball is authored, not a lookup collapse.** Measured, in order:

1. The `IMPACT` table **does** carry distinct entries, `buildings` → `ANIMATION large_fireball`,
   `default` → `SURFACE_ANIMATION he_ground_effect` (`--dump-weapons=wep_06`). The `default` entry
   uses the `SURFACE_ANIMATION` slot, not `ANIMATION`; a reader that reads only `ANIMATION` would
   see nothing there, which is why `WeaponDef` keeps both slots.
2. The engine's per-surface lookup **does** differentiate, though not where this measurement
   expected. It selects on the struck material's surface **id**, not on the texture name, and the C1 `g306` hangar's colliding polygons carry `default`(0),
   not `buildings`(11), so the same shot now logs `-> 0/default … fx=he_ground_effect`, measured.
   The `buildings` row (`large_fireball`) needs a material actually tagged the `buildings` soil
   type, which almost nothing in this install is. The two rows differ; what changed is which
   geometry reaches which row.
3. `he_ground_effect` (`he_control.zrd.json`) `CALL_ANIMATION`s **`large_fireball` itself**, at
   `AT_NODE he_ring, 0, 12, 0`, plus `call_he_ring`, `call_he_ring1`, two `call_hetrails_up`
   columns, a `he_light`/`he_light1` flash pair and a `FBFX_COLOR_FROM_TO` screen flash.

So dirt is a **superset** of buildings: same fireball, plus the ring stack, the trail columns and
the light flashes. Both surfaces are *supposed* to show the same fireball, and it is the dominant
visual, which is exactly what makes them read as "identical" in the air. Making dirt a light flash
would mean deleting the fireball the data calls, i.e. inventing content.

⚠ **The material `soil` field IS what the IMPACT lookup keys on**, ****, and
the reverse of what this page said until then. The `IMPACT` block's names are the game's global
surface registry, the block is an array indexed by surface id, and the struck material's `soil` id
picks the row (`analysis/surface-classification/FINDINGS.md`; the
`weapons.md` `IMPACT` section has the shipped per-id counts). The polygon's **texture name**
(`SceneBuilder.ClassifySurface`) decides nothing about a weapon impact any more. The "MechWarrior-3 leftover" gloss on the field is not used; the same field
turned out to drive the crash/touchdown choreography vectors; it drives both families.

⚠ **An id no weapon NAMES plays the `default` row** ([weapons.md](weapons.md#an-id-the-weapon-never-names-inherits-the-default-row)).
So a hit on `dirt`(13), `fire`(5), `airstrip`(8) or `dzone`(12) material, 0–10.6 % of a chapter's
collidable area, worst in C2, draws and sounds the weapon's ordinary ground impact. A struck
aircraft reads `default`(0) itself, since every plane material carries soil 0
([org/weaponImpact.md](../org/weaponImpact.md) "Which row a struck aircraft reads"). An id a weapon
does name and leaves empty is the silent case.

⚠ **Material tagged the `buildings` soil type is vanishingly rare, so building hits are
legitimately `default`.** Only C1 carries any measurable `buildings`(11) area at all (273 polygons)
and the other seven chapters carry none, C2's `nycity` towers and C1's `g306` hangar walls are
100 % / dominantly `default`(0). A run that never reaches the `buildings` row is the map's content,
not a bug. To photograph the `default` row's rocket burst on wall geometry, aim at the hangar
(C1 `g306` ≈ `(-4258, 172, -6405)`).

### Explosion rings, the per-type ground decals

Each ordnance type's ground burst carries a **ring mesh**, not a particle: a flat 8.4 m quad the def
activates, scales up and fades out. This is the visual signature that tells the types apart.

| Rocket | `IMPACT` anim | ring def (`NAME` → `ANIMATION_NAME`) | ring node | texture |
|---|---|---|---|---|
| ARMOR (`wep_05`) | `ap_ground_effect` | `ap_effect` → `call_cracks` | `ap_cracks` | `ring_ap` (yellow-green) |
| BOOM (`wep_06`) | `he_ground_effect` | `he_ring` → `call_he_ring`; `he_ring1` → `call_he_ring1` | `he_ringer`; `he_ringer1` | `ring_he` (violet-fringed white) |
| SONIC (`wep_08`) | `sonic_ground_effect` | `sonic_ring1..5` → `ring_up1..4`, `ring_down1` | `sonic_ring` (one per root) | `ring_sonic` (pale cyan) |

Timings are authored and must not be retuned: HE's ground ring scales 1→7 over 1.6 s behind a 0.2 s
opacity fade-in and a 0.6 s fade-out; its upper ring (called `AT_NODE he_ring, 0, 12, 0`) scales
1→20 over 2.0 s. The sonic rings are five staggered copies with authored start scales
(`sonic_ring2/3/4` reset to 0.6/0.7/0.8) so they read as an expanding stack.

**The sonic burst's lasting shape is `ring_down1`, and it lies on the struck surface.** All five
sonic rings are called `AT_NODE sonic_emit1, 0, -5, 0`, five metres under the impact; `ring_up1..4`
rise 20 to 30 m from there over the first second, while `ring_down1`, called at `SEQUENCE_OFFSET 1.2`,
translates from +30 to +6 in that frame over 0.3 s and then grows 1→5 over 2.6 s where it lands,
about a metre over the surface. That single flat annulus expanding for some three seconds is what
the burst reads as; the four upper rings are the opening flash.

⚠ `ring_down1` shares `sonic_emit1` with `sonic_puff1`, whose own copy of that node it translates
30 m up to draw the vapour column. A runtime that lets the callee drive the caller's node places the
ground ring in the air; the rule that keeps them apart is in
[org/sequences.md](../org/sequences.md)'s tier chain.

⚠ A ring is reset **`INACTIVE`** (HE) or **`ACTIVE` with `OPACITY_STATE OFF`** (AP, sonic). Only the
first starts it invisible: an `OPACITY_STATE` argument says whether translucency is ENABLED, so `OFF`
draws the ring at full opacity and the sonic rings are on screen from the first frame, each one
taken away again by its own `OBJECT_OPACITY_FROM_TO` ramp. Anything that decides "does this template
show?" must honour both spellings, and must never assume an idle template is inactive.

⚠ Ring nodes carry `intersect_surface`, so a naively built template gets colliders, and the
authored scale (up to ×20 on a 8.4 m quad) would leave an invisible ~170 m plate at the blast site.
Effect templates are presentation only and are built with collision suppressed.

## Ordnance effects and projectile prototypes

See [ordnance effects and projectile prototypes](weapon-effects/ordnance.md).

## Muzzle and tracer textures

The per-ammo appearance is texture-driven, on the **same four-way axis as the `wep_X0`–`X3`
ammo types**. In each chapter's `texture/`:

- **Muzzle flash:** `{slug,dum,ap,mag}_muzzle1` / `_muzzle2`, a two-frame flipbook per ammo
  (the `1`/`2` frame pair, see [anim-definitions.md](anim-definitions.md)).
- **Tracer:** `tracer_slug` / `tracer_dumdum` / `tracer_armorpierce` / `tracer_magnesium` on the
  crossed streak quads, and `slugtip` / `dumdumtip` / `armourpiercetip` / `magnesiumtip` on the tip
  disc just past the streak's leading end. The generic `tracer1` is bound by no gun prototype (the
  four ammo types cover every gun in the install). Per-prototype model indices and the streak's
  measured geometry are decoded in [`org/tracers.md`](../org/tracers.md).
- **Not tracer textures**, despite sitting in the same texture range: `shell1` / `shell2` are the
  **ejected casing's**, and `atorp` is the aerial torpedo's, neither on the ammo axis. The casing
  pair traces `textures.json` 104/105 → `materials.json` 108/109 (`Textured`) → `models.json`
  model 60 → the `g1` node, whose `parent_indices` names `gunshell` as its only parent, so they are
  the skin of the very casing mesh the C22 ejection wiring instances per shot (see the footnote
  under [Projectile prototypes](#ordnance-effects-and-projectile-prototypes)). The `rabbit_blur` nodes near
  `g1` in the node list are neighbouring ammo prototypes' streak children, not its parents.

### Engine wiring (M3, C24; A3), flash shape + ammo texture

`ProjectilePool` resolves each weapon's ammo index from its `FIRE` `ANIMATION` binding
(`MuzzleAmmoIndex`: `muzzle_burst_slug`/`_dum`/`_ap`/`_mag` name the type directly; the base
`muzzle_burst`/heavy-mount `muzzle_burst2` carry no suffix and default to slug). The rendered
flash is the **triad**, three `_muzzle1` quads 120° apart sharing one continuous per-shot roll,
matched to the reference stills' 3-lobed burst, **anchored to the firing muzzle node**, riding
the plane as the def's `AT_NODE` placement implies (a world-fixed flash is flown through at
speed). The def authors ONE `mb_spinflame` node with a 3-way `RANDOM_WEIGHT` roll (30°/80°/140°);
what the original engine renders from that, one picked branch or all three at once, is not
recoverable from the data. The pick-one reading (one rolled quad playing the
`_muzzle1`→`_muzzle2` flipbook) was implemented and **rejected at the controls (
`BL-263`)**: it does not reproduce the stills, and what stands is a documented remake-only rule.
The `_muzzle2` frame is not played by the flash; the impact stand-in spark keeps reusing it
through its own separate pool, on every struck surface but an aircraft.

The quads are **not drawn for the guns of a pilot whose own view is the full Cockpit (mode 6)**,
which is what the retail captures show from inside the canopy: no flash at all, only the interior
lit by the shot. Nose (mode 7) and every other aeroplane on screen keep theirs, so the rule is per
shooter (`ProjectilePool.CockpitViewOfPilot`), not per session. The `PLAYER_1ST_PERSON` light pair
is unaffected and is the thing doing the lighting.

## Unresolved bindings

Of the **57** distinct asset names referenced across all 48 weapons' `FIRE`/`FLYOUT`/`IMPACT`
bindings, **52 resolve** to a reader above or a gamez prototype root, and all **23** referenced
sound defs resolve in [sounds.md](sounds.md). **Five names have no locatable definition**, they
appear only as references inside `weapons.json`, with no matching reader animation or gamez node
in any of the 8 chapters:

| Unresolved | Referenced by | Slot | Likely |
|---|---|---|---|
| `bld_damage.flt` | gun `IMPACT` `buildings` | IMPACT | defined by no install file; the original's parse leaves the slot null and draws nothing ([../org/weaponImpact.md](../org/weaponImpact.md)) |
| `rcochet1` | gun `IMPACT` | IMPACT | a ricochet spark effect |
| `call_small_flash` | `FIRE` | FIRE | a small muzzle-flash variant |
| `f18sparks2` | `IMPACT` | IMPACT | an impact-spark effect (dev-named) |
| `flak_effectplayer` | flak `IMPACT` `player` | IMPACT | a player-surface flak variant (cf. `flak_effect`); the original stores a null row pointer for it and draws nothing on a direct strike, while a flak's fused bursts read `default` ([../org/ordnanceTypes.md](../org/ordnanceTypes.md), "Which row a burst reads") |

These are **leads for Wave D**, not confirmed content: each is a named binding whose asset was
not found in this install's extraction. **D30 confirmed all five inert for impacts:** none names
a gamez model root, so `ProjectilePool` instances nothing for them (no crash). A gun's
`bld_damage.flt` takes no stand-in either, since the original draws nothing for it.

## Evidence & limits

This page states current format facts. Claim-specific evidence and limits remain beside the claims they support.
