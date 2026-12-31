# Per-view cameras and base field of view, decoded from `crimson.exe`

Read out of the retail executable with Ghidra (static analysis of the shipped x86 build,
`crimson.exe`, `language x86:LE:32:default`), 2026-08-18. The player's first-person camera
positions are additionally read from the decoded plane scene graphs under
`extracted/…/planes/nodes.json`. Every claim below names the function or address it came from.

Everything here is a description of *behaviour*. No decompiler output is reproduced; the
addresses are given so any claim can be re-checked at source.

⚠ **This page is a decode, not a proposal.** Where it disagrees with a remembered behaviour, the
decode wins and the disagreement is a note.

**Where the neighbours live.** The engine's *external-camera tuning* (distance, catch-up, third-person
eye height and pitch, look-behind, death/crash/flyby placement) is the shared zrdr reader
[`../formats/camparam.md`](../formats/camparam.md), that page carries the field rules but
no FOV and no first-person data. The crash, death and flyby geometry and lifecycle live on that
page too, field formulas included.

## The headline

The original has **exactly two base horizontal field-of-view numbers, 60° and 80°**, and which one
applies is decided **per camera mode** (the live mode at `camera + 0x14c`). The wide 80° belongs to
**exactly one view, the Cockpit view (mode 6)**; every other mode, including the Nose view (mode 7)
and all 3rd-person/chase modes, uses 60°.

Two findings will not be guessed correctly:

- **The Nose view and the Cockpit view are the same camera point.** Both place the camera at the
  plane's **`cockpit_camera` marker**, there is **no separate nose camera marker and no per-mode
  camera offset** anywhere. Mode 7 (nose) is the same physical position as mode 6 (cockpit); it
  differs in *rendering* (the cockpit interior and some plane nodes are hidden), runs player
  head-look without the Cockpit-only autohead, and uses the narrower 60° FOV.
- **A single 62° vertical FOV, which the port assumed before this decode, does not exist in the
  binary.** The 62°-in-radians constant `1.082104` (`63 82 8a 3f`) is absent. The base is **60°
  horizontal FOV**, with the single **80°** first-person cockpit exception.

## How the per-view FOV is gated

The live camera mode lives at **`camera + 0x14c`** (a byte of the camera object
`DAT_0064ef78`; the same register that decides first-person placement). The per-frame FOV getter is
`FUN_0042b660`:

| Gate | FOV function | Constant |
|---|---|---|
| `camera + 0x150 != 0` **and** `camera + 0x14c == 6` | `FUN_006024d9` | **80°** horizontal (`1.3962634` rad) |
| any other mode | `FUN_00602508` | **60°** horizontal (`1.0471976` rad) |

`camera + 0x150` is the plane bound to the camera (non-zero in normal play on the player's plane),
so in practice the gate is purely "is the mode 6".

## The camera modes

Every mode `0`–`9` is dispatched by `FUN_0042c5c0` (the camera-object position dispatcher;
the scene-object twin `FUN_0042dc20` mirrors it) to a per-mode placement, then hands to the
shared render-camera `FUN_0042ba70`. Only **modes `6` and `7` are first-person**, and only
**mode `6` is 80°**.

| Mode | Position dispatcher | View | FOV (H) | ~V @ 4:3 | Interior | Head-look |
|---|---|---|---|---|---|---|
| `0` | `FUN_0042c7f0` | **Chase / 3rd-person** (smoothed, `camparam` distance) | 60° | 46.8° | - | look-around, floor `−π/2` |
| `1` | `FUN_0042ca50` | Chase behind (fixed world angle) | 60° | 46.8° | - | - |
| `2` | `FUN_0042c7f0` +flag | Chase variant (fixed-scale) | 60° | 46.8° | - | - |
| `3` | `FUN_0042cb70` | Chase behind, turn-flippable (+side) | 60° | 46.8° | - | - |
| `4` | `FUN_0042cb70` +flag | Chase, same base, −side offset | 60° | 46.8° | - | - |
| `5` | `FUN_0042ce00` | **Crash**, one world point `crash_horiz`/`crash_y` off the impact, continuously aimed at the aircraft | 60° | 46.8° | - | - |
| **`6`** | `FUN_0042d980` | **Cockpit** | **80°** | 64.4° | **drawn** | look-around + autohead, floor `0` |
| **`7`** | `FUN_0042d980` | **Nose** | 60° | 46.8° | hidden | look-around, floor `0` (autohead off) |
| `8` | `FUN_0042cf10` | **Death**, one fixed world point chosen on callback event `0x0f`, continuously aimed at the destroyed player | 60° | 46.8° | - | - |
| `9` | `FUN_0042db40` | **Flyby**, camera holds a **world** position, re-aims at the plane, re-sites to a new spot on the `camparam` flyby trigger | 60° | 46.8° | - | - |

The modes pair up around shared handlers: `(0,2)`, `(3,4)` and `(6,7)` share a placement
function and differ only by the boolean flag each passes in, in `(6,7)`'s case the difference is
the cockpit-vs-nose split below. Modes `1`, `5`, `8`, `9` each have a handler of their own. All of
the non-first-person handlers read distance/eye geometry from the `camparam.json` chase table
(`DAT_0064efd0`), so they are all chase/external poses rather than first-person ones.

### Modes 5, 8 and 9 are the STATIC cameras, and they share one lifecycle

The crash cut, the death camera and the flyby are the three poses that hold a WORLD point instead of
riding the aeroplane. Each per-frame handler opens the same way: if the shared placement flag
`DAT_0064ef2c` is set, choose a point and clear the flag; then sit on that point and re-aim at the
aircraft's world position. The mode setter `FUN_0042c280` raises the flag from a 10×10 from/to table
at `00621380`, and entering `8` or `9` from any of `0`, `6`, `7` raises it. They also share one
terrain clearance, which no chase pose takes: `FUN_0042c5a0`, the chase path's own clearance hook,
is a stub in the retail build. The field-level formulas, the clearance and the flyby's re-site
cadence are in [`camparam.md`](../formats/camparam.md).

### Only three views are player-selectable: Chase `0`, Cockpit `6`, Nose `7`

The player-facing view selector falls back to exactly three valid modes. `FUN_0042c210` rejects
any candidate that is not `0`, `6` or `7` (it stores the accepted value in `DAT_0064ef94`);
`FUN_0042c1f0()` just reads that stored value back. The selector key handler `FUN_004414a0` takes
the requested view and, if it is not one of `{0, 6, 7}`, falls back to **6** (cockpit) before
applying it through the setter `FUN_0042c280`. `FUN_00443de0` applies the stored desired view at
game start / on the cycle key. So the selectable set is:

| Mode | Player-selected view |
|---|---|
| `0` | **Chase** (3rd person) |
| `6` | **Cockpit** (interior, 80°, free-look) |
| `7` | **Nose** (no interior, 60°, player head-look with autohead off) |

Modes `1`, `2`, `3`, `4`, `5`, `8`, `9` are **not** accepted by the player's three-view cycle,
they are internal or context camera modes, which is why `FUN_0042c210` rejects them. Mode 9 has a
separate direct input path: the alive-player F7 handler enters it at `00489430`–`00489447`. The
controls data names F7 **"Access Chase View"** (`MSG_LOOK_FLYBY`) and the cycle binding **"Cycle
Cockpit Views"** (`MSG_LOOK_FORWARD`), which walks Cockpit → Nose → Chase.

**"Access Chase View" is the flyby, a world-fixed, re-siting camera**, not the ordinary following
chase. F7 enters mode **9** through the alive-player input path at `00489430`–`00489447`. Its
handlers are `FUN_0042db40` (per-frame hold/aim/transition) and `FUN_0042e1f0` (re-site).
`FUN_0042e1f0` chooses a fresh world position from the authored random radius and
velocity-projected longitudinal ranges, applies the shared static-camera world-collision clearance, and
stashes it in `DAT_0064ef08/0c/10`. `FUN_0042db40` holds that position and re-aims at the aircraft
each frame. Once the randomized watch deadline has passed, exceeding the randomized switch distance
requests a re-site on the next frame; every re-site redraws the placement, watch, and threshold.
The exact field formulas and provenance are in [`camparam.md`](../formats/camparam.md). The options menu labels the
positions "external" (`MSG_OPT_3RD_PERSON`), "cockpit" (`MSG_OPT_COCKPIT`) and "default view"
(`MSG_OPT_DEF_VIEW`).

### Mode 8 is the death camera

Both death-effect callback paths consume event `0x0f`, require the armed entity to be the player,
and enter mode 8 (`00470912`–`0047093c`, `00480764`–`00480794`). The gate is a per-aircraft one-shot
flag at `obj + 0x91f`, which the handler clears, plus the object being the player's own
(`DAT_0071c298`). `FUN_0042e0b0` chooses one fixed world point from the `death_*` fields when the
mode is entered. `FUN_0042cf10` then holds that point and re-aims at the destroyed player every
frame; there is no periodic re-frame. The respawn routine `FUN_0047f1f0` clears the flag and returns
the camera to mode 6. The friendly semantic name of callback event `0x0f` remains unknown; its gate
and effect do not.

⚠ **This label collides with the chase camera's own look-around key set.** The chase camera runs
the same head-look controller decoded below through
`FUN_0042c7f0`, driven by the same numpad snap cluster and menu-labelled `F9`-`F12` **External
Camera** keys, and the menu's `F7` **Access Chase View** binding is exactly this section's
"Access Chase View", i.e. the flyby (mode 9), not the look-around. CSVM binds `F7` to the flyby for
that reason, and the snap cluster, the centre key and the mouse to the one head in every view; the
four **External Camera** keys are left unbound, since they are not among the controller's own key
slots and CSVM already spends `F10`-`F12` on its own instruments.

### The in-binary strings expose no view-name tokens

Beyond those binding labels, the executable holds **no friendly view-name strings** for the modes
(`Chase`, `Cockpit`, `Nose`, … used as display text). The HUD initializer `FUN_00454e70` reads only
two keys from the HUD data archive (`hud_v2.zrd`): `POSITION_1ST` (`00624f28`) and
`POSITION_3RD` (`00624f38`). ⚠ **Despite the names, these are not a per-view gauge layout.**
`FUN_00454e70` reads them into a text widget built per section (`AIR_SPEED`, `ALTIMETER`, `GUNS`,
`MISSILES`, `HEALTH`, `NITRO`), the six values share one x at 0.02 spacing in y, and the column is
written only under `DAT_00624df0`: a debug text readout, not dial placement
(`docs/formats/hud.md`, "Cockpit gauges"). So the small per-view display names seen in-game come
from the HUD/video-menu **data files**, not the ship binary, but the *selection wiring* above pins
which mode is which player view.

### Modes 6 and 7 are the only first-person views

- Both route through the first-person placement `FUN_0042d980`; `FUN_0042dc20`/`FUN_0042c5c0`
  dispatch themselves, neither uses chase-position math.
- Both set the first-person flag `DAT_009fd17c` via `FUN_004e7100`.
- The mode setter `FUN_0042c280` treats exactly `6` and `7` as the first-person pair (both reach
  `FUN_004e7100` with a set arg; the other modes branch elsewhere).

### Mode 6 = Cockpit (interior rendered)

The decisive signal is a **render gate in the per-frame player draw** `FUN_0049fb00` (its sole
caller is the main game tick `FUN_004a0220`): the **cockpit interior model `cockpit1`
(`DAT_0071c314`) is drawn only when `camera + 0x14c == 6`**. The interior node is shown via
`FUN_004cca30(..., 1)` before the interior draw and hidden again via `FUN_004cca30(..., 0)` after
it. So mode 6 is the interior cockpit view, and it is the only view that draws it. Mode 6 also runs
the wider 80° FOV.

### Mode 7 = Nose (no interior, autohead off)

- The interior is **not** drawn (the `FUN_0049fb00` gate requires mode 6).
- `FUN_0042d980` calls the head-look controller `FUN_0042d010` **unconditionally in both
  first-person modes**, mode 7 does not disable head-look. What mode 7 gates off is only the
  **autohead** (idle turn lead) branch inside that controller; player-driven look (snap,
  free-look, center key) is identical in Cockpit and Nose. A third caller runs the same controller
  for the chase camera: `FUN_0042c7f0` calls `FUN_0042d010(0xbfc90fdb, 0)`, the literal
  `0xbfc90fdb` is `−π/2`, so chase gets a full elevation range where first person is floored at
  level (0). Decoded fully, with the states/constants/smoothing law, in
  ["Head-look controller"](#head-look-controller) below.
- In the per-view object handle `FUN_0042e5e0`, mode 7 additionally hides the `dontmove`
  (`DAT_0071c30c`) and `markers` (`DAT_0071c310`) scene nodes during the render (and, like mode 6,
  hides the plane's `healthy` body `DAT_0071c308` during the render), leaving an unobstructed
  forward look. **Contents, census over all 11 airframes:**
  `markers` is 25 nodes, 24 mesh-less reference points (`cockpit_camera`, `target`, `ground_level`,
  `pylon1-8`, `firepoint1-8`, `map`, `exhaust1/2`, `ladder_pos`, `cf_light`) plus one mesh,
  `cockpit_light`, the cockpit lamp; `dontmove` is the propeller group (`wing_flare1/2`,
  `staticprop1`, `prop1`, `prop1b`, `nitroprop1`). So mode 7's extra hiding is the prop disc plus
  the cockpit lamp and whatever hangs on the marker nodes (mounted pylon ordnance, muzzle flashes).

**Remake-only, both presentations:** mode 6 keeps `dontmove`, so the original draws the outside
model's wingtip lights and prop discs against `cockpit1`, a different model, and they float beside
its fins and nacelles. The port seats them on the interior in mode 6 instead
(`Flight.Hud.CockpitReseat`):
- A light on its outside fin's peak moves to the same side's interior fin peak, with a point light
  of its own in the cockpit pass. A fin peak is the highest fixed vertex on a rudder's hinge line.
  Only the Warhawk's lights qualify; the Peacemaker's and Kestrel's sit elsewhere on the wing.
- A light with no interior wingtip under it is hidden in mode 6: the Firebrand's and Devastator's
  pair, and the Kestrel's `wing_flare1`. Every other light stays where the original draws it.
- The Warhawk's two side props move onto hand-fitted noses of the interior nacelles. Its centre
  prop is behind the panel and stays.
Each copy keeps its authored size in airframe metres and the interior's −4.70° tilt. A model pack
interior carrying the airframe's own control surfaces (`Mech3.PlaneBuilder.InteriorHoldsAirframe`)
has its wings at their true place, so every light's copy stands at the light's own place and the
props stay as built.

The interior's own control surfaces turn about their mesh's leading edge
(`Flight.Airframe.ControlSurfaceAnimator.LeadingEdge`), also remake-only. Their node origins sit off
the hinge, 0.65 to 0.67 m on the Warhawk's ailerons and elevators and 0.04 to 0.36 m elsewhere, so
turning about the origin swings each surface out of its wing. The outside surfaces, whose origins
lie on the hinge, turn about their origin as before, and so do the surfaces a model pack adds to the
interior (`docs/formats/model-packs.md`, "Added control surfaces").

**Which interior surfaces move.** The original and CSVM move a surface only when it is a named
node; a surface baked into a static interior mesh holds still in both. The original finds its
surface nodes with one by-name search of the whole plane tree, `cockpit1` included, and stops each
of the six lists at the first missing index (decode: `docs/org/flightModel.md`, "The original's
control-surface animation"). An interior surface therefore moves only when every lower index of its
name exists somewhere in the plane. CSVM applies the same stop
(`Mech3.Files.ControlSurfaces.InNumbering`, used by `Flight.Airframe.ControlSurfaceAnimator.Build`), so
the table holds for both.

| Airframe (node) | Interior surface nodes | Moves |
|---|---|---|
| Warhawk (`player_warhawk`) | `l/r_aileron2`, `l/r_elevator2`, `l/r_rudder2` | all |
| Peacemaker (`player_peacemaker`) | `l_aileron2`, `l/r_elevator2`, `l/r_rudder2` | all |
| Kestrel (`player_kestrel`) | `l/r_elevator2`, `l/r_rudder2` | all |
| Devastator (`player_pfighter`) | `l/r_aileron3`, `l/r_elevator2` | all |
| Bloodhawk (`player_bhawk`), Firebrand (`player_fbrand`), Brigand (`player_brigand`) | `l/r_aileron2` | all |
| Hellhound (`player_avenger`), Balmoral (`player_balmoral`) | `l/r_aileron3` | **none**: no `l/r_aileron2` exists, so the lists stop there |
| Fury (`player_fury`), Hoplite (`player_autogyro`) | none | none |

The Devastator's `l/r_aileron3` move because its outside wings carry both `aileron1` and `aileron2`.
The Fury's interior wings, their trailing-edge surfaces and the wingtip fins are polygons of the one
`outside` model, so nothing in its cockpit view deflects.

## FOV constants and aspect correction

The two base numbers are stored **in radians as horizontal half-angle constants**, side by side in
a data table at `0060409c` (`60°`, `80°`, `50.0`, `2.5`):

| Constant | Float | Bytes | Degrees (H) |
|---|---|---|---|
| `1.0471976` | half of 60° | `92 0a 86 3f` | **60°** |
| `1.3962634` | half of 80° | (table at `0060409c`) | **80°** |

The `0x3f860a92` 60° literal is also used by the player aim-camera `FUN_0049d940` and the main
tick `FUN_004a0220`; `FUN_0042b570` (frustum/projection setup) carries `0.5235987755982` = 30° =
60°/2. FOV is stored in radians, the animated-in-script loader `FUN_00502da0` converts degrees to
radians via `0.017453292`.

The two FOV functions aspect-correct the stored **horizontal** angle to the stored **vertical**
value. The original ships 4:3 modes only (a 16:9 capture is dgVoodoo presenting that 4:3 render),
so there is one aspect in play and the correction is the ordinary one at it:

```
vertical = 2 · atan( tan(H/2) / (4/3) )
```

Applying it: 60° H → **46.8° V**; 80° H → **64.4° V**. Those verticals are the **4:3** frustum's,
not a 16:9 one's. The projection is built out of the horizontal half-angle, so the *base* number to
store or port is horizontal.

⚠ **The factor 0.75 has two readings and only one is real.** `1/(4:3)` and `(4/3)/(16/9)` are both
exactly 0.75, so a live-aspect divisor fits the pinned numbers just as well as the plain conversion
does and cannot be told apart by arithmetic. The 4:3-only mode list is what separates them: there
was never a second aspect for the engine to divide by. Reading the coincidence the other way makes
the horizontal angle invariant and the vertical shrink as a viewport widens, which is what CSVM
shipped until `CameraController.HorizontalToVerticalFovDeg` dropped the live-aspect term.

CSVM's port therefore takes these verticals as fixed and lets the horizontal grow with the viewport:
80° across at 4:3, 96.4° at 16:9, 131.8° at 32:9, one law for a fullscreen window and a splitscreen
pane alike. Aspects past 4:3 are outside anything the original ran, so this is the port's own choice
about a case the decode does not cover, not a reading of the binary.

⚠ **The two `CAMERA_STATE` / `CAMERA_FROM_TO` functions (`FUN_00502da0`, `FUN_00503e70`) are
animated/in-script FOV changes only** (`.ani` `H_FOV`/`V_FOV` events). They are not the base
per-view FOV and must not be wired to the engine's base FOV. The `.ani` cockpit sequence
(`player-gi_1stperson`) carries **no** FOV, it only shows/hides the interior and plane, so the
base FOV is not authored in animation data.

## Where the first-person camera sits

Both modes 6 and 7 run the same placement `FUN_0042d980`:

```
camera_world = plane_world_pos + plane_rotation · (DAT_0071c328, DAT_0071c32c, DAT_0071c330)
```

`(DAT_0071c328, 32c, 330)` is the plane-local offset of its **`cockpit_camera` marker**, read out
by the cockpit loader `FUN_00473480` from the `cockpit_camera` scene node (via `FUN_004d1cc0`),
with a fallback of `DAT_0075d1b8/bc/c0` = `(0,0,0)` (the plane origin) when a plane has no such
node.

⚠ **No wobble is added at placement, the first-person camera inherits it from the plane.**
`FUN_0042d980` reads the plane's raw orientation basis directly and applies zero shake of its own;
the random-walk wobble state is written onto the **camera object** (component blocks via
`FUN_0042c070`, e.g. high_speed block 4 at `camera+0xd4/+0xd8/+0xdc`) and consumed by
`FUN_0042c0e0` (in the render layer) to rock the **plane node's** rendered rotation. So both 6 and
7, being plane-mounted, inherit the wobble automatically and are not handled differently from each
other, see
[`shakes.md`](shakes.md). The chase/3rd-person modes read the plane position/attitude but sit
outside the rocking node, which is why `damage_shakes` gives the chase camera its own authored
half.

### Per-plane `cockpit_camera` offsets (local body frame)

Decoded from the plane scene graphs (`extracted/…/planes/nodes.json`), accumulated from below the
plane root through `markers`. Most markers sit on the fuselage centerline a little above the local
origin; the Kestrel and the Peacemaker seat the pilot off the centerline. The eleven player
airframes:

| Airframe | Plane node | `cockpit_camera` translate (x, y, z) |
|---|---|---|
| Bloodhawk | `player_bhawk` | `(0, +0.75, −0.20)` |
| Devastator | `player_pfighter` | `(0, +0.75, −0.20)` |
| Fury | `player_fury` | `(0, +0.75, −0.20)` |
| Hoplite | `player_autogyro` | `(0, +0.75, −0.20)` |
| Hellhound | `player_avenger` | `(0, +0.75, −0.20)` |
| Balmoral | `player_balmoral` | `(0, +0.70, −0.34)` |
| Brigand | `player_brigand` | `(0, +0.83, +0.72)` |
| Firebrand | `player_fbrand` | `(−0.08, +1.17, −0.91)` |
| Kestrel | `player_kestrel` | `(+1.98, +0.75, −1.21)` |
| Peacemaker | `player_peacemaker` | `(−1.80, +0.95, −0.44)` |
| Warhawk | `player_warhawk` | `(0, +2.31, +3.30)` |

### Axis convention (fixed from the default fighter's cockpit sub-nodes)

- **−Z = forward (nose), +Z = aft.** The Devastator is a canard: its elevators `rt_elev2`/`lft_elev2`
  sit at **z = −37**, ahead of the eye with the gauges (`g743` at z = −11.8), and its ailerons at
  z ≈ +56. The rear seat `pass_st` sits at **z = +37.86**, behind the eye. The Kestrel's tail-boom
  rudders (`lrudder3`/`rrudder2`) sit at z = +315. The head-look code's own forward vector is
  `(0, 0, −1)` at `0x00604080`.
- **±X = wingspan**, the ailerons sit at **x = ±63**.
- **+Y = up**.

So a cockpit camera at `(0, 0.75, −0.2)` is on the fuselage centerline, 0.75 units above the local
origin and marginally toward the nose. There is **no `nose_camera` node and no per-mode offset**,
mode 7 reuses the exact `cockpit_camera` point.

This is the convention `docs/formats/gotchas.md` censuses over 6,728 `AT_NODE`/`PUFFER_STATE` uses,
nose at **−Z**. `PlaneBuilder`/`SceneBuilder` never axis-flip a GameZ node's local transform when
building the Godot tree, so a raw translate like `cockpit_camera`'s lands in Godot's frame
unswapped, the same as every firepoint and pylon.

## The external camera's distance, and the zoom axis that only goes outward

`FUN_0042c7f0` places every external camera on the aircraft, the look-behind included: its second
argument is the look-behind flag, and the two arms differ only in which bounds pair they take and
whether the zoom is applied. Field offsets into the resolved `camparam` block (`FUN_0042f700`,
the live block pointer `DAT_0064efd0`) are `+0x00` `dist`, `+0x04` `dist_factor`, `+0x08`
`dist_vary`, `+0x0c` `dist_catch_up`, `+0x10` `dist_min`, `+0x14` `dist_max`, `+0x18`/`+0x1c` the
`back_dist` pair. Distance is built in three steps, in this order:

1. **A speed law with an acceleration term** (`0042c993`-`0042c9ae`):
   `d = dist + dist_factor·V + dist_vary·(V − V̄)·f`. `V` is the aircraft's own speed
   (`[obj+0x934]`); `V̄` is a lagged copy of it in `DAT_0064ef14`, eased toward `V` every frame at
   `dist_catch_up` through the shared exponential `FUN_00460490`; `f` is the direction factor
   below. So `dist_vary` is the throttle transient's gain and `dist_catch_up` its relaxation rate,
   and the ratio `dist_vary / dist_catch_up` is the steady-state metres of excess per m/s² of
   along-path acceleration.
2. **A clamp into an authored pair** (`0042c9ae`-`0042c9d3`), chosen by where the camera is
   pointed. The forward-facing pair is `[dist_min, dist_max]` and the look-behind pair
   `[back_dist_min, back_dist_max]`; a partly swung view takes the linear blend
   `(back + fwd)/2 + (fwd − back)/2·f` on each end (`0042c8f7`-`0042c934`), with the same `f` in
   step 1. `f` is the view direction's own longitudinal component (×`0.988936`): `+1` looking
   straight back down the flight path, `−1` in the look-behind arm, which hard-codes it.
3. **The zoom axis, added OUTWARD** (`0042c9db`-`0042c9ea`): `d += zoom · 10.0`, the metre span a
   literal at `0x00603390`. It is a flat span, not a fraction of the airframe's own distance.
   `0042c9d6` skips this step entirely when the look-behind flag is set.

⚠ **The zoom axis rests at its NEAR end and can only travel outward.** Its value is `[0, 1]` with
`0` the rest pose, so the authored `dist_min` is where the view opens and `dist_min + 10` is the
far end of the pilot's travel. The far end of the pilot's travel is therefore NOT `dist_max`:
`dist_max` bounds the speed-driven distance of step 2, before the zoom is added on top of it.

The axis itself is the tail of `FUN_0042d010`. Key `0x43` (**External Camera Zoom In**, numpad
`+` in the shipped table, [input.md](input.md)) drives the target `DAT_0064ef30` toward `0` at
`2·dt`, key `0x44` (**Zoom Out**, numpad `−`) toward `1` at the same rate, clamped `[0, 1]`; the
shown value `DAT_0064ef38` then eases toward it at `1.5/s`. Zoom In is the dead direction at rest.
Three sites put the axis back to `0`, and they differ in what they write:

- **Camera init** (`FUN_0042b730`) writes the shown value `DAT_0064ef38` at `0042b779` and the
  target `DAT_0064ef30` at `0042b783`, so the view opens at the near end with nothing to ease.
- **Entering chase mode `0` from any other mode** (`FUN_0042c280`) writes both as well, `0042c33d`
  and `0042c347`, so the view **snaps** to the near end. The test is the new mode alone
  (`TEST EAX,EAX` / `JZ 0042c33d` at `0042c31f`); the `00621380` from/to table only raises the
  placement flag `DAT_0064ef2c` and gates nothing here. A call naming the mode the camera already
  holds returns at `0042c28f` before any of it, so it resets nothing.
- **The head-look centre key `0x3e`** writes the target alone at `0042d566`, beside the two
  angles, so the shown value eases back at `1.5/s`. Its flag `[EBP-1]` (set at `0042d3b3`) is read
  only at `0042d547`, inside the free-look arm (`DAT_0064ef68 == 1`, `0042d4c6`), and only on a
  frame with no direction held. In snap (state `0`) the centre key leaves the zoom alone, and
  padlock discards the slot outright (below).

Nothing else writes the axis, so every mode change into the chase view returns the pilot to the
near end.

**Which flows reach the mode-`0` entry.** The player's own destroy definition raises code `3` at
its head (`0047e0ec`): `FUN_0042c280(0)` at `0047e0fe`, called only while the selection is not
already `0`, so a pilot shot down in the chase view keeps the zoom and one shot down in the cockpit
or the nose has it snap to the near end. The respawn does not go through mode `0` from the death
camera. The multiplayer return step `FUN_00470a10` first runs the restore `FUN_00480480`, which
moves a camera left in the crash (`5`) or death (`8`) mode to the cockpit (`FUN_0042c280(6)` at
`00480508`, and the same test at `00480620`). Entering `6` takes the head-only tail at `0042c351`.
The step then places the aircraft (`FUN_004969b0`) and re-selects `DAT_0071c300` at `00470ad0`.
That global has one writer, the death report `FUN_00498a90`, which saves the selection at
`00498ae8` when the death is reported. A saved `0` therefore enters chase from the cockpit and
snaps the zoom again. Single player has no respawn at all: code `12` ends the mission.

⚠ **The easing dt is WALL time, not a fixed step.** `FUN_00460490` multiplies its rate by
`DAT_009ad744`, and `FUN_0059c0c0` (`0059c0c0`-`0059c141`) builds that global once per rendered
frame as a `GetTickCount()` delta in seconds, optionally held between a min and max frame time
(`0063b160` gates the clamp, `0063b158`/`0063b15c` are its ends) and multiplied by a one-shot scale
that resets to `1.0` every frame. The only writer of that scale is `FUN_0059c1f0`, called with
`2.0` from the toggled double-speed key at `0048810f`. So every rate in this page, the head-look
smoothing and the zoom included, is **per real second**, and no measured-to-sim conversion belongs
on one.

CSVM's port is `CameraController.ExternalRadius` (steps 2 and 3), `UpdateDynamics` (step 1's speed
law) and `DistTransient` (step 1's transient, reading `dist_vary`/`dist_catch_up` straight off
`CamParams`). The direction factor `f` has no port: CSVM's look-behind takes the forward radius
whole, so the transient is never inverted and the blended bounds are never formed.

**Remake-only: Keep Camera Zoom** (Game Options, on by default, `Utils/CameraZoomMemory.cs`). On,
none of the three resets above applies, and this machine's first player's zoom is saved in the
options file when its target settles and restored at camera init. Off, the port resets as the
original does: a selection into Chase from Cockpit, Nose or the flyby snaps both values to `0`, the
destroy callback's return (`CameraController.ResetToChase`) snaps them only when it changes the
selection, and the free-look centre key resets the target alone; nothing is saved. The other
splitscreen panes keep their zoom through the resets while it is on, but each camera init opens them at
the near end. `--det` reads neither key, so a golden flies the option on at the near end.

⚠ **Undecoded: the order of code `3` and the death report.** Whether `FUN_00498a90` saves the
selection before or after code `3` moves it to `0` decides whether a multiplayer pilot shot down in
the cockpit respawns in the cockpit or behind the aeroplane. The port respawns every pilot in the
selection `ResetToChase` left, the chase view.

## The chase rig

The forward arm of `FUN_0042c7f0` builds the chase camera's DIRECTION and AIM from the head's shown
angles and the two `thirdp_*` fields, then scales the direction by the distance above:

1. **The swing** (`0042c881`-`0042c8a2`): elevation `e = DAT_0064ef58 + thirdp_pitch` (the block's
   `+0x28`, which the reader `FUN_0042f700` stores as the authored degrees × `0.017453292`), azimuth
   `a = DAT_0064ef5c`. `FUN_0053f550(a, e)` returns the quaternion
   `(cos e/2 · cos a/2, sin e/2 · cos a/2, cos e/2 · sin a/2, −sin e/2 · sin a/2)`, which is a turn
   by `e` about the plane's right axis followed by `a` about its up axis.
   `CameraController.ChaseSwing` is the same rotation.
2. **The rig vector** (`0042c8a7`-`0042c8d5`): `(0, thirdp_height · w² · 1.0145, 1.0145)` in the
   plane's frame (+Y up, +Z astern), with `w` the swing's scalar part and `1.0145` the float
   `0x3f81db23`, written once as a literal for Z and read from `0x006040c0` for Y. `thirdp_height` is
   the block's `+0x24`, stored raw: a dimensionless rise per unit astern. `w²` is 1 with the head
   settled, ½ on a flank and 0 dead ahead, so the lift fades as the head swings round.
3. **Turned and scaled** (`0042c8d8`, `FUN_0053fb40` = `q v q*`; then `FUN_0042c670`): the swung
   vector, multiplied by the clamped and zoomed distance, is the camera's offset from the aircraft.
   Its length is therefore `1.0145 · √(1 + (h·w²)²)` times the distance, about `1.024` settled.
4. **The aim** (`FUN_0042c670`, `FUN_0053f920`): the camera's orientation is the eased aircraft
   frame times the same swing quaternion, so the camera looks along the swung nose, not at a point.

### The catch-up: two eased aircraft frames

`FUN_0042c670` (called at `0042ca40`) turns the offset and the aim each by an aircraft frame of
its own: a quaternion that eases toward the aircraft's live orientation (`obj + 0x150`) every frame.
Neither frame carries the head's swing; the swing is applied whole on top of them.

- **Position.** The frame `DAT_00621510` eases at `pos_catch_up · k` (the block's `+0x20`). The
  swung rig vector, turned by it (`FUN_0053fb40`) and multiplied by the distance, is added to the
  aircraft's LIVE position (`obj + 0x204`). So the offset's direction lags; the world position
  never does, and the aircraft's apparent size holds at any speed.
- **Aim.** The frame `DAT_00621520` eases at `look_catch_up · k` (the block's `+0x2c`), and the
  camera's orientation is that frame times the swing quaternion (`FUN_0053f920`).
- **The ease** is `FUN_004607b0`. It forms `t = rate · DAT_009ad744`, the wall-time frame dt above.
  At `t ≥ 1` the frame lands on the live orientation outright. Otherwise it turns `t` of the
  remaining rotation the shorter way round: the left delta `live ⊗ frame*` (`FUN_0053f9b0`) raised
  to the power `t` (`FUN_0053fed0`, angle times `t`, taking the negated quaternion's arc when the
  scalar is negative), pre-multiplied onto the frame (`FUN_0053f920`) and renormalised
  (`FUN_0053f850`). That is a slerp by the fraction `rate · dt`, **linear in dt**. ⚠ It is not the
  scalar ease `FUN_00460490` that `dist_catch_up`, the head angles and the zoom take, whose fraction
  is `1 − e^(−rate·dt)`. Both square roots in the quaternion ease are the bit-trick estimate
  `(bits >> 1) + 0x1fc00000`; in the power its error cancels to first order, and the
  renormalisation is exact at unit length.
- **The swing factor** (`0042c937`-`0042c96a`): `k = 1 + 1.977872 · √(x² + y²)`, with `1.977872` the
  float `0x3ffd2ae9` at `0x006040b8`, `1.0` at `0x006032dc`, and `(x, y, z)` the swung rig vector of
  steps 2 and 3 per metre, in the plane's frame. `√(x² + y²)` is how far the camera sits off the
  flight path's axis. Settled on the default block it is `0.1349`, so `k = 1.2667` and the position
  eases at **2.53/s**, the aim at **3.80/s**; Balmoral's higher rig gives `k = 1.3943`. A flank view
  or one straight up sits a whole radius off the axis (`k ≈ 3.0`), dead ahead almost on it
  (`k ≈ 1.01`). The distance law's direction factor `f` is the same vector's `z` times `0.988936`
  (`0x006040bc`), half the swing gain.
- **The look-behind arm** hands the same function a fixed rig: the vector `(0, 0, −1)`, the
  half-turn quaternion `(0, 0, 1, 0)` about up, and both rates unscaled (`k = 1`). It eases the same
  two frames, so switching between the chase view and the look-behind never re-seeds the lag.
- **Seeding.** `FUN_0042dcf0` copies the live orientation into both frames when `FUN_0042c7f0`
  finds the placement flag `DAT_0064ef2c` set. The mode setter `FUN_0042c280` raises it from the
  table at `00621380` (int32, `[from·10 + to]`) on entering mode `0` from any mode but `2`: the
  cockpit, the nose, the flyby, the crash and the death cameras all hand over to a seeded frame.
- A third ease in the same function, the clearance hook's height at `5.0/s` (`0x40a00000`, into
  `DAT_0064ef8c`), carries nothing: the hook `FUN_0042c5a0` is the retail stub.

What that gives at the controls: a steady roll at `ω` leaves the aim frame `ω/3.80` behind the
wings, so the picture's horizon rolls late, by about 24° at 90°/s, and catches up once the roll
stops. The offset frame trails by `ω/2.53`, but the offset sits only 7.6° off the roll axis, so the
camera itself swings about 4.5° round the tail.

What that gives with the head settled, on the shipped blocks: the camera sits **7.57°** above the
tail (`atan(0.138)` less the `0.29°` pitch; Balmoral's `0.2`/`0.2°` gives **11.11°**), the
aircraft sits `atan(thirdp_height)` = **7.86°** below the image centre whatever the pitch, and the
pitch tilts the whole rig, offset and aim together, by a third of a degree. The level numpad keys
follow from `w²`: the flanks sit at about **3.7°** and the nose-on view 0.29° below level.

CSVM's chase camera is this law, through `CameraController.AuthoredRig`, at the distance law
above; the authored rig is the one that reads as the original's chase camera at the controls. The
catch-up is `CameraController.EaseFrame` on two frames scaled by `CatchUpScale`, and the
look-behind (`BackView`) rides the same frames unscaled. A first-person view, a static cut or the
paused orbit leaves the frames unseeded, and the next chase or look-behind frame seeds them off the
live attitude, the port of the mode-change seeding. The look stick's absolute swing, which the
original has no counterpart for, turns the finished pose about the eased frames and does not feed
`k`.

## Head-look controller

Decoded from `FUN_0042d010`. Three callers share it: the
first-person placement `FUN_0042d980` (both Cockpit and Nose, elevation floor `0`, autohead flag
cleared for Nose); the chase placement `FUN_0042c7f0` (floor `−π/2` via the literal `0xbfc90fdb`,
autohead off, at `0042c877`-`0042c87c`). CSVM's port is `HeadLook` (`src/Flight/Camera/HeadLook.cs`), one
instance per pilot, floored per frame by whichever view places it
(`CameraController.StepHead`), and turned into a chase offset by `CameraController.ChaseSwing`.

⚠ **The chase placement adds the authored `thirdp_pitch` to the head's elevation before it
builds the swing, and lifts the camera by `thirdp_height`.** "The chase rig" below has the whole
law. The look-behind arm never calls `FUN_0042d010` at all and writes a fixed rig instead, on the
same eased frames.

- **State byte** `DAT_0064ef68`: `0` snap, `1` free-look, `2` padlock. CSVM carries all three as
  `HeadLook.LookMode`, written by the same three keys and padlock's exit alone, never by a device
  moving, so the numpad and the remake's mouse look both obey the mode the keys chose.
- **Mode writers.** Three command handlers own the byte, and every change passes through one of
  them: `0x00489450` writes `0` (its keybind page's "Access Snap Look Mode", key `K`);
  `0x00489460` zeroes the targets and the shown angles (`DAT_0064ef60/64/58/5c`) and then writes
  `1` ("Access Smooth Look Mode", key `J`); `0x004894a0` writes `mode = (mode == 2) ? 0 : 2`
  (`SUB EAX,2; NEG EAX; SBB EAX,EAX; AND EAX,2`, no recognised function there, read with
  `disassemble_bytes`), the padlock toggle (Track Target, key `L`, command slot `0x38`,
  `docs/org/input.md`, `MSG_CMD_PADLOCK_WATCH`, keyboard only with no joystick binding). Unlike the
  `J` handler it zeroes nothing, so the head enters and leaves padlock from wherever it was
  pointed. Camera init `FUN_0042b730` writes `0` and zeroes the
  shown angles at `0042b747`, so a level load starts in snap. A snap direction pressed while
  padlocked writes `0` through the first of these, which is how state `2` leaves by the writers it
  arrived through.
- **A frame with no look input** reads differently per state, which is the modes' real
  behavioural difference: state `0` zeroes both angles, so a released snap direction returns the
  head, while state `1` leaves them untouched, so a pan parks the head where it was pointed until
  the centre slot `0x3e` or a state `0` writer moves it.
- **The look stick follows the same split (remake-only).** The original binds no axis to look, so
  CSVM's right stick has no decode; it is fitted to the two states. In state `0` it aims absolutely
  and a let-go stick returns the view. In state `1` it is a rate, the free-look arm's own law below
  with the stick's deflection in place of the normalised direction: the angles move by
  `2·dt·deflection`, and a stick back inside its centre band adds nothing, so the view stays where
  it was turned. It takes the pan's ceiling and azimuth stop but not its floor: in state `0` the
  stick looks down to the absolute aim's lower edge (`-PadLookPitchMaxDeg`) in every view, and in
  state `1` to that edge or to the placing view's floor where that is lower, so first person's
  level floor never leaves the stick's lower half inert. The numpad and the mouse pan keep the
  original's level floor in first person, so a pan from a pose the stick left below level first
  returns the view to level. Both
  views take it through the head; the chase view's absolute swing stands aside while
  `HeadLook.PadRates` holds. The centre key, `J` and `K` return a turned view as they return a
  parked pan.
- **Angles.** `DAT_0064ef60` is elevation above level (`0` = level, `π/2` = straight up, clamped to
  `[0, π/2]` in the input paths, the original's head never looks below level in front of the
  clamp; the caller-supplied floor above is a SEPARATE, per-caller bound); `DAT_0064ef64` is
  azimuth, wrapped to `±π` (`FUN_00460ab0`).
- **Snap (state 0).** The POV/keyboard direction becomes an angle in hundredths of degrees;
  azimuth is that angle negated, ×0.01×π/180. Elevation: within 0.1° of forward → straight up
  (`π/2`); within ±0.09° of a 45°/135°/225°/315° diagonal → 45° up (`0.7853982`), all four
  diagonals, fore and aft alike; any other direction → level. Nine key slots (`0x3a`-`0x42`)
  compose an (x, y) direction; `0x3e` is the center slot (zeroes elevation, azimuth and the zoom
  value in free-look).
- **Free-look (state 1).** Elevation `+= 2·dt·cos(hat angle)`, azimuth `+= 2·dt·sin(hat angle)` per
  frame, a pan rate of **2 rad/s** (~114.6°/s), `DAT_009ad744` the per-frame dt (appears as
  `dt + dt`). The hat angle is negated first (`×−0.01×π/180`), so pointing right pans right. The
  same eight key slots feed this arm: their composed (left, forward) pair is normalised by
  `FUN_00538aa0` and used as the (sin, cos) pair directly, so a held numpad key pans the head at
  the same rate, a diagonal included, and a frame with no slot held leaves the angles alone.
  CSVM routes the numpad through this arm in `LookMode.FreeLook` and through the snap table in
  `LookMode.Snap`.
- **Padlock (state 2).** `0042d016`/`0042d020` (`CMP [0x0064ef68],2` / `JNZ 0042d2d1`) make the
  padlock arm the fall-through; it reads the local player's target wrapper at
  `DAT_0071c298 + 0x948` (`0042d026`-`0042d033`).
  - **With a target:** the wrapper's `+4` entity yields a position through virtual slot `0`
    (`0042d054`-`0042d059`); the delta against the plane's `+0x204`/`+0x208`/`+0x20c`
    (`0042d07c`-`0042d093`) is rotated into the plane's frame by the 3×3 at `+0x180`
    (`0042d09b`-`0042d0f7`, rows `+0x180`/`+0x18c`/`+0x198`); then
    `DAT_0064ef60 = atan2(y, sqrt(x² + z²))` (`0042d10e` `FSQRT`, `0042d119`) and
    `DAT_0064ef64 = atan2(−x, −z)` (`0042d12b`).
  - **The caller's floor is the only clamp** (`0042d133`-`0042d146`,
    `if (elevation < param_1) elevation = param_1`): no ceiling, since `atan2` already bounds
    elevation to `±π/2`, and **no azimuth limit at all**, so the head reaches dead astern.
  - **No rate limit and no padlock-specific smoothing.** The targets snap to the bearing every
    frame; the shared shown-angle exponential above is the whole of the lag.
  - **No target:** `0042d035`/`0042d03f` write both targets `0.0` and `JMP 0042d14b`, skipping the
    floor clamp, and the autohead gate below then accepts the frame, so a padlocked head with
    nothing selected idles exactly as a released snap does.
  - **Leaving.** The exit scan `0042d14b`-`0042d2cc` polls the POV hat (`FUN_00536c70(0)` at
    `0042d157`, valid when `≠ 0xffff`) and the eight direction slots `0x3a`-`0x3d`, `0x3f`-`0x42`;
    slot `0x3e` (centre) is polled and its result **discarded**, so the centre key is inert while
    padlocked. `0042d2a1` (`OR ESI,EBX` / `JZ`) keeps the state when nothing is pressed, and
    `0042d2c2` (`MOV [0x0064ef68],0`) makes **any** look direction leave into snap. The scan runs
    after the bearing, so the frame a direction arrives on still aims at the target.
- **The tail wrap.** Before the exponential, `FUN_00460b10(&target, shown − π)` wraps the azimuth
  target onto the near side of the shown angle by `_DAT_0071b3fc` = `2π`, and `FUN_00460ab0` wraps
  the result back to `±π`. It runs in all three states, but only padlock produces a target at the
  `±π` seam, so a target crossing dead astern is followed **across the tail** rather than swung
  back through the nose. CSVM scopes the same wrap to its padlock arm alone, which leaves the
  snap and free-look paths (whose targets are clamped well inside `±π`) exactly where they were.
- **Smoothing.** The displayed angles (`DAT_0064ef58/5c`) approach their targets exponentially,
  `shown = target + (shown − target)·e^(−rate·dt)` (`FUN_00460490`; `FUN_00460410` a cubic Taylor
  `e^(−x)` for `x < 0.1`): elevation rate **3.0/s**, azimuth rate **5.0/s** (τ ≈ 0.33 s / 0.20 s).
  The external camera's zoom value smooths at 1.5/s, moves at `2·dt` on keys `0x43`/`0x44`,
  clamped `[0, 1]`, the section above has its direction and what it feeds.
- **Autohead** (the idle turn lead, the gated tail block `0042d61c`-`0042d7c5`): the gate is
  `(mode == 2 && no target) || (mode == 0 && no direction)` (`0042d627`-`0042d64f`), so it never
  runs in free-look. With that met and the caller's autohead argument set (the option byte
  `DAT_0071dacc` AND mode ≠ 7, so Nose gates the whole branch off, not just the input), the head is
  aimed where the nose will point `autohead_turn_time` seconds on at the present turn rate:
  1. **The vector is the angular velocity, not the linear one.** `0042d655`-`0042d660` read the
     camera subject's `+0x16c` (the plant's world-frame angular rate in its quaternion half-angle
     units, [`formats/vehicle.md`](../formats/vehicle.md) "The engine slot's pitch and gain";
     `org/flightModel.md`, "The stored vector is a quaternion half-angle rate"). `0042d68b`-`0042d6d3`
     rotate it into the body frame by the ROWS of `+0x180` (`+x` right, `+y` up, `+z` aft).
  2. **Scale and cap.** `0042d6d5`-`0042d6f6` multiply all three components by `autohead_turn_time`
     (`_DAT_0071c464`); `0042d6fe`-`0042d747` cap the vector's magnitude at `autohead_turn_max`
     (`_DAT_0071c468`), scaling all three when it is strictly greater. The roll component stays in
     the magnitude, so a fast roll shrinks the pitch and yaw share of a capped lead.
  3. **Rotate the nose.** `0042d754` passes the vector to `FUN_0053fbf0`, the plant's own exp map
     `(cos |v|, sin |v| · v/|v|)`, identity at `|v| = 0`, which turns by `2|v|`; `0042d766` rotates
     the forward vector `(0, 0, −1)` at `0x00604080` by it through `FUN_0053fb40` (`v' = qvq*`).
     The integrator `FUN_0048e580` applies the same exp map to `ω·dt` and pre-multiplies the
     orientation (`FUN_0053f920`, `q ⊗ orient`), so the rotated vector is the nose's body-frame
     direction after `turn_time` at a constant rate. The head therefore leads into a turn, and a
     plane whose rates have died has the head straight ahead.
  4. **Angles.** Elevation `atan2(y, sqrt(x² + z²))` at `0042d78e`, azimuth `atan2(−x, −z)` at
     `0042d7a0`, the padlock's own pair; elevation floored at `autohead_turn_min_pitch`
     (`_DAT_0071c46c`, `0042d7ae`-`0042d7bb`), below the input paths' own `0` floor.

  All three are `player.json` keys (loader `FUN_004735b0`, globals `0071c464/468/46c`): shipped
  `0.75`, `2.86°` (stored ×π/180 and doubled by `FADD ST0,ST0` at `004745f5` = 0.0998 half-angle,
  so the head leads the nose by at most 0.1996 rad = 11.4°; the compiled fallback `0x3dcccccd` =
  0.1 at `004745ff` is not doubled), `−3.0°` (stored −0.0524 rad). CSVM's port is
  `HeadLook.AutoheadTarget`, fed `FlightModel.BodyRates`, which is already the body-frame
  half-angle rate.
- **Fixed head-pitch offset.** `FUN_0042d980` applies a constant extra rotation of
  **−0.08203 rad = −4.70°** (`0xbda7ff58`) about the elevation axis when building the view basis,
  in both first-person modes.

## What this means for CSVM

| | Original | CSVM today |
|---|---|---|
| Per-view base FOV | two horizontal constants: **60°** base and **80°** only for cockpit mode 6 | matched: `CameraController.HorizontalToVerticalFovDeg` drives Cockpit from the 80° and every other view, first-person Nose and external alike, from the 60° base (`CameraController.ExternalFovDeg`, written by `GameSession` and `Launcher` onto every world camera) |
| FOV axis | stored/ported as **horizontal** half-angle, converted at the 4:3 it ran | matches: one horizontal base converted once, the vertical then held at every viewport shape |
| First-person pair | modes 6/7 share the `cockpit_camera` position; differ in interior render, head-look, FOV | `PilotViewMode` implements Cockpit/Nose as camera modes |
| Cockpit interior gate | drawer (`FUN_0049fb00`) draws `cockpit1` only in mode 6 | `CockpitVisibility` enforces the same mode gate |
| **Flyby** ("Access Chase View") | world-fixed, re-siting camera (mode `9`): holds a world point, re-aims at the plane, re-sites on `camparam` flyby trigger | landed as `StaticCameras`, on `F7` and `--view=flyby` |
| **Death camera** | mode `8`: one spot from the `death_*` fields when the player is destroyed, held while the wreck falls | landed as `StaticCameras`, entered by the player's own destruction |
| Static-camera terrain clearance | `crash_chord_y`/`crash_elev`, taken by the crash cut, the death camera and the flyby alike | landed as `StaticCameras.LiftClearOfWorld`, taken by all three |
| Camera position | per-plane authored `cockpit_camera` offset, read from the model (`player_pfighter` `(0,0.75,−0.2)`) | landed: `MarkerRig.FindNamedMarker` / `PlaneBuilder.CockpitCameraOffset` (A2) |
| Head-look controller | snap, free-look, padlock, center key, autohead, one shared state machine, three callers (first person + chase) | landed as `HeadLook`, one head for every view: the snap cluster, the centre key and the mouse aim the cockpit and swing the chase camera alike, each frame floored by the view that places it, and `K`/`L`/`J` state the mode the original's three selectors state, which the numpad and the mouse both obey |
| Padlock (Track Target) | state `2`: the head snaps onto the selection's bearing every frame, floored by the caller and unlimited in azimuth, any look direction returning it to snap | landed as `LookMode.Padlock`, reading `TargetSelection.Current` through `HeadLook.TargetOffset` and following the same tail-crossing wrap |
| Chase rig | `thirdp_height` lifts the camera `7.57°` above the tail with the head settled, `thirdp_pitch` tilts the rig, and the camera aims along the swung nose, offset and aim each on an aircraft frame eased at its catch-up rate | matched: `CameraController.AuthoredRig` places and aims the chase camera off the same two fields, on two aircraft frames eased at `pos_catch_up`/`look_catch_up` times the swing factor, the look-behind on the same frames unscaled |

The camera is placed faithfully today: the plane's `cockpit_camera` offset read from the model (no
hardcoded 0.75), both first-person views sitting at it, the interior drawn + head-look + 80° for
Cockpit, the interior hidden + head-look with autohead off + 60° for Nose, and 60° for every
3rd-person mode, the chase and the nine fixed numpad poses, look-behind, the pad look-around, the
crash and death cuts and the flyby, plus the debug freecam and animation lab that draw the same
world. The static model viewer keeps its own 50° framing: it shows a model on a stage, not one of
the original's views.

⚠ **Two fits made against the old 62° assumption are owed a re-judgement, not a re-measurement.**
The overcast sky match and the tracer screen-size floor (`docs/org/tracers.md`, "How the floor
itself is computed") were each settled by eye or by arithmetic against a 62° vertical frustum, and
a 46.8° one magnifies the same world by 1.39× at the same distance. Re-fitting either against the
same footage without re-judging what it should look like would carry the old base forward inside a
new number.

**The interior is authored in its own space, and the two spaces are not a similarity apart.** The
interior looks down −Z (the built dials sit straight ahead at z ≈ −10.6), while the interior's own
elevators sit at y −10.5 where the exterior's sit at −0.40;
the scale that fits the interior's wings to the hull's span runs from 0.030 (Bloodhawk) to 0.078
(Balmoral). It is a stylised model built to be looked at from one point, not a scaled copy of the
aircraft, so the framing is scale-invariant and `PlaneBuilder.InteriorScale` chooses only how the
interior composites against world geometry.

⚠ **The interior is not a human-proportioned room at any single scale.** All eleven share one
instrument assembly whose main dials are 2.0 interior units across, centred 10.6-12.7 units from
the eye (the Warhawk's 7.9), inside a tub 22-39 units wide. At 0.04 m per unit the dials are the
79 mm standard instrument and a canopy, where there is one overhead, clears the eye by
0.22-0.36 m, but the panel sits only 0.42-0.51 m away (the Warhawk's 0.32 m) and the tub is 0.9-1.6 m wide: depth is
compressed and width is stretched, which is what an 80° flat view wants. Ten interiors (all but the
Warhawk) also carry a flat head-and-shoulders plate 0.16-1.8 units behind the eye. These distances
are from the interior's origin. From the original's eye (below), where both views sit, the dials
sit 10.6-12.4 units away on every airframe, the Warhawk's 11.9.

### Where the eye sits in the interior

`cockpit1` hangs under the plane root with no transform of its own (`Initial`), and the mode-6 draw
in `FUN_0049fb00` renders it with the main camera, `FUN_004d6ac0(*DAT_0064ef78, DAT_0071c314, 0, 1)`,
the camera that `FUN_0042d980` stands on the `cockpit_camera` marker. Nothing rescales or re-places
the interior first, so the eye in the interior is the marker's numbers read in interior units. The
data agrees on every airframe:

- **The tub is built round that point.** The Kestrel's centre gauge column, artificial horizon,
  compass, rear seat (`pass_st`) and turret sit at x 1.97-1.99 against its marker's 1.98; the
  Peacemaker's at −1.81 against −1.80; the Firebrand's at −0.08 against −0.08. The other eight sit
  on x 0, where their markers are.
- **The sight glass is dead ahead of it.** From the marker point the glass centre lies within 0.73°
  across and 1.26° up or down of −Z on all eleven. From the interior's origin it sits 2.90° to
  15.67° high (Warhawk), and 8.66° right (Kestrel) or 10.25° left (Peacemaker).

The Kestrel's and Peacemaker's pilots really sit off the aircraft's centreline: the Kestrel's
marker is on the right boom, the open seat with the rear turret behind it. So the outside eye is
faithful, and only the eye inside the interior moved.

Both views take the original's eye: `PlaneBuilder.InteriorMount` mounts the interior untilted with
the marker's numbers on the marker, and `PlaneBuilder.InteriorEye` hands that point to the flat
cockpit pass (`CockpitOverlay`), `XrCockpit` and the collimated reticle. The camera carries the
−4.70° head-pitch offset and the interior does not, as in the original, so the sight glass and the
gun pipper both sit on the nose axis. `InteriorEyeTests` pins that on all eleven airframes. Head-look
is not applied to the mount.

⚠ The interior's origin is not an eye. Drawn from it, the sight sits 2.90° to 15.67° high and up
to 10.25° to the side. Tilting the mount by the −4.70° head-pitch offset does not repair it: that
leaves the gun pipper 0.60° (about 6 px at 720p) off the sight ring on the best airframes and the
sideways offsets untouched.

### The passenger seat

`pass_st` is a modelless node, a direct child of `cockpit1` on all eleven player airframes and on
no AI airframe. It sits 20 to 52 interior units aft of the eye and 8 to 16 below it, so a carried
passenger is seen only when the head turns aft in the Cockpit view.

Seating is mission data; `crimson.exe` holds none of these names. `apassengers` is a parentless
library root in every chapter's gamez, holding `passall` and nine character cards (`p_spks`,
`p_pick`, `p_jack`, `p_bjon`, `p_fas`, `p_ilsa`, `p_ub`, `p_swan`, `p_waldo`). Each card is a flat
`CylindricalY` facade, unlit, authored in interior units, all nine shipped active. A mission's
`add_<name>` (`passengers.zrd`) hides the nine in its `RESET_STATE`, then switches its one card on
and runs `OBJECT_ADD_CHILD` parent `pass_st`, child `apassengers`. `rem_pas` hides the nine and
detaches the group.

The engine makes `pass_st` the flown aircraft's own: the vehicle setup `FUN_00476250` calls
`FUN_00477680`, which strips the `.t` suffix from the player's `cockpit1` subtree and appends it to
every other `cockpit1` subtree, so only the player's seat answers to the name. The compiled pointer
the `add_*` definitions carry is the aircraft archive's index 2032, the Balmoral's seat, offset by
the chapter's cross-archive base. `cockpit1` is switched off outside the interior pass
(`FUN_0047e080`, `gwNodeSetActive(cockpit1, 0)` at `0x0047e17a`), and `FUN_0049fb00` draws it only
while the player is alive in mode 6, so no external view and no Nose view draws the passenger.

| Mission | Seated by | Card |
|---|---|---|
| CM01 (C3/M01) | `startanims: call_add_jack` | `p_jack` |
| CM07 (C1/M02) | `cabpkup_player` after callback 951 | `p_ilsa` |
| CM11 (C2/M02) | `lookat_pickfordpkup` and `trailer_player` | `p_pick` |
| CM16 (C4/M01) | nothing: `add_spks` has no caller in the install | none |

CSVM stands the group up once per world under a switched-off holder (`WorldSession`'s staged
props), and indexes the flown aircraft's interior beside its airframe (`AircraftStage.StageFlown`),
since the cockpit pass lifts `cockpit1` out of the model. The `add_*` call then resolves `pass_st`
by name to that interior, which is the `.t` rule's effect. The group sits on the seat at its authored
pose, the identity. CM11's `lookat_pickfordpkup` calls `add_pick` with no operand, which places a
library root at its caller, so the group's authored rest is recorded when it is stood up and the
seating writes it back.

In co-op the group goes to the episode owner, on every machine. That first `add_pick` seats it on
player 1's aircraft, and callback 11 then puts the episode owner's aircraft in the node table in
place of player 1's. Taking an aircraft out of the table leaves the chapter's nodes that hang on it
their rows (`AnimRuntime.UnstageRebased`), so `trailer_player`'s `add_pick` still finds the group and
moves it to the one `pass_st` the table holds. Pinned by `campaign-coop-pickup-seat`.

An airframe swap leaves a passenger behind. CM07's `hdchute1` calls `rem_pas` before the swap, but
its twin `hdchute1b`, picked when `hdrop_direction` is active, does not, so callback 965 comes with
`p_ilsa` aboard. The swap's `FUN_0047fcb0` takes the old airframe's node out from under `player` and
hangs the new one there; it moves no passenger, so the new aircraft's rear seat is empty. No later
definition of that mission seats her again. CSVM deletes the group with the old aircraft and drops
its rows in the same frame. Pinned by `campaign-hangar-handover`.
A pilot who flies the drop in a Bloodhawk already is no such case in the original. `FUN_0047fd50`
returns before the swap where the player's def is the named one, so she stays aboard until
`hooked_to_klondike` calls `rem_pas`. CSVM rebuilds the aircraft every time and leaves her behind there too.

## The enhanced presentation's own chase cue (remake-only)

The distance law, its transient, the chase rig, its two eased frames, the FOV constants and the
head-look rates are the decoded ones under `--graphics=enhanced` too, so a roll trails by the same
`pos_catch_up`/`look_catch_up` ease in both presentations. The faithful path writes the same camera
pose and the same FOV to the bit whether or not the cue is stepped. The enhanced presentation adds
cues that the original has no counterpart for, each TUNE. The two FOV cues live in
`CameraController.StepEnhancedCues` and are off in a headset, which sets its own field of view:

- **The FOV widens with speed.** `RestoreExternalFov` and `ApplyFirstPersonFov` add up to 6° to
  their angle, zero at and below 0.6 of the airframe's rated max speed (`fd_speed`, `PlaneStats`),
  rising linearly to the full 6° at rated max and held there in a dive past it. The cockpit
  interior's own camera (`CockpitOverlay`) adds the same widening, so the panel and the world
  behind it keep one angle. The crash, death and flyby cuts take the built-in angle through
  `ApplyDecodedExternalFov`, because a cut holds a framing rather than riding the aeroplane.
- **The nitro kick.** While the boost burns the same widening takes 3° more, eased in and out at
  10°/s.
- **The buffet.** `PlaneShake.SetSpeedRatio` opens the `high_speed` block's drive early for a human
  pilot: from 0.75 of rated max speed it ramps to the rattle of a 3 % overspeed at the authored
  gate, and the authored excess adds on above it. It is off in a headset.

⚠ Enhanced has no attitude lag of its own. The decoded ease already trails a roll (about 4.1° on
the offset and 21.7° on the aim after a one-second 90°/s roll), and a faster lag in its place reads
stiffer than the faithful camera, while one stacked on it lags the camera twice.

## The level chase camera (remake-only)

A seat on the Assisted control scheme (`BindingProfile.ControlScheme`) flies the same rig, easing, speed
distance, zoom and look-stick swing; only the attitude the two eased frames chase changes.
`LevelChase.Step` replaces the aircraft's attitude with a frame that keeps its forward and takes a
level right axis. ⚠ Do not de-bank after the ease: the frames would trail a banked attitude and the
view would roll on every turn entry.

The frame's right axis rests on one of the two level rights, ±(forward × up). Which one is carried
from frame to frame, never chosen toward the sky:

- **Outside 20° of vertical** the target is the level right nearer last frame's target. Through a
  pitch loop the aircraft's wing stays on it, so the view pitches over the top with the aircraft and
  shows the world upside down there.
- **The target flips** to the other level only when the aircraft's wing is more than 110° from it
  (`FlipPastRad`, 20° past knife-edge). A held knife-edge, or a steep turn wobbling about 85°, keeps
  one level; the recovery roll from inverted after a loop crosses the margin and flips it.
- **The frame rolls to the target at 240°/s** (`RollRateRad`), faster than a 180°/s aileron roll so
  it never falls half a turn behind. The roll is measured through the wing (frame to wing, then
  wing to target), so the half turn after a flip goes the way the aircraft is rolling.
- **Within 20° of vertical** (`XrMount.VerticalConeCos`) the level is undefined. The right axis and
  the target are carried by projection onto each new forward, and nothing flips, so a roll on the
  vertical leaves the frame still. Carrying tilts the right axis when the nose passes beside
  vertical (5.8° for a 3° miss), and the frame rolls back to level at the roll rate on leaving.

Rejected: `XrMount.NoRoll`'s sky-side up turns the view half over in one frame past vertical, the
"sky always up" view the plan's Decision 5 declined; the VR chase covers that flip with a cut. A roll
that is a fixed function of bank cannot both keep a 60° turn level and pass knife-edge smoothly: a
narrow transition band amplifies a wobbling bank near 90°, and a wide one tilts the horizon in an
ordinary steep turn. The 20° margin and the 240°/s rate are TUNE, for the controls.

**The head turns in the level frame.** The flat Cockpit and Nose views of an Assisted seat take the
same frame: the eye stays on the `cockpit_camera` marker in the aircraft's axes, and the view
(`FirstPersonPose`) turns in the level frame, so the interior rolls around a level horizon. The
cockpit pass (`CockpitOverlay.Sync`) aims its camera through the same frame, or the panel and the
world part by the bank. One hold serves the chase and the cockpit, so a view switch carries it.
`CameraController.HeadFrame` names the frame the head's angles turn in, and every aim the head is
given has to be taken in it:

- **Padlock.** `FlightController.PadlockOffset` takes the target's offset in `HeadFrame`. Taken in
  the aircraft's axes, the bearing misses the target by the bank (28° to 42° at 60° to 80° of bank).
- **Autohead.** `HeadLook.AutoheadTarget` leads the nose in the aircraft's axes, where a banked
  turn's lead reads up through the canopy. `CameraController.ToHeadFrame` turns it into the level
  frame through `HeadLook.Reframe`, where the same direction lies along the horizon into the turn.

The first-person elevation floor applies in the level frame, so a padlocked target below the level
horizon holds the head at level. The VR views keep the aircraft's axes.

## Views under a headset (remake-only)

A headset turns the view with the player's own head, so a stereo session (`--xr-mode on` or
`--xr-sim`) gives the seat the headset flies a VR form of each camera (`FlightController.Headset`,
`CameraController.Headset`). `Flight/Rigs/XrRig.cs` places the XR origin from the pose each camera
write leaves and the `XrAnchor` it names (`XrMount.cs`). The flat camera holds that same pose, so
every reader of it agrees with the headset. No flat pane takes any of this.

| Camera | Under a headset |
|---|---|
| Cockpit, Nose | The eye at the `cockpit_camera` marker plus the plane's seated eye offset, in the aircraft's own axes, without the flat view's head pitch. Nose hides the interior as the flat view does. |
| Chase | A fixed offset behind and above the aircraft in its own axes (`XrChase.Rigid`): the settled authored rig at `dist` held to `[dist_min, dist_max]`, so 14.9 to 25.9 m out and 7.57° below the level gaze, 11.1° on the Balmoral. No eased frames, no swing, no zoom, no speed in the distance and no speed FOV. `--xr-chase=level` takes the same offset in the aircraft's axes with the roll dropped (heading and pitch kept, right axis horizontal). |
| Snap, free-look, padlock, the centre key, the look stick, look-behind, zoom | Inert. The head stays level and forward and reads no input. |
| Opening view | Cockpit, unless `--view=` names a view, whatever the saved Default View says. |
| The destroy callback's view reset | Back to the opening view, where the flat game returns to the chase view. |
| Crash cut | The authored spot, facing the impact on a level heading. |
| Death camera | The authored spot, holding the level heading that faces the nearest point of the aircraft's track ahead (`XrMount.Watch`), so a passing aircraft crosses the view and swings at most about 90° round. |
| Flyby | The authored spot's flank offset, but `StaticCameras.VrBehindM` (20 m) behind the tail instead of ahead of the nose, held for the drawn watch time plus `VrExtraWatchS` (1 s). Each new spot is a cut whose level heading faces the aircraft, which then flies away ahead of the seat. |
| A spent pilot watching another aircraft | The VR chase on the watched aircraft. |
| A presenting cutscene | Not around the seat: the theater screen plays it as a stereo pair over a dark surround (`Display/StereoPair.cs`). The origin stands at the cutscene camera's eye, so the sky centres where the pair is drawn from, on the level heading it held as the cutscene took the camera. A shot change inside the cutscene is no cut. |
| A camera another owner drives: the spectator and photo-mode cameras, the weapon lab's orbit | That camera's eye with its heading only. |

Nothing in this table rolls or pitches the player's horizon except the aircraft the player flies:
Cockpit, Nose and Chase ride its attitude, and every other camera is level. A static camera holds its
heading instead of re-aiming, because a turning origin is a turn the seated body never made; a flyby
passing at 6 m would otherwise yaw the world at hundreds of degrees a second. The headset's flyby sits
behind the aircraft so that the heading facing it at the cut keeps it ahead of the seat; from the
original's spot ahead, that heading leaves the aircraft passing behind the seat.

**Why the chase rides the attitude.** The VR chase is specified as rigidly attached to the aircraft,
with no spring lag, no speed FOV and no swing, and the comfort aids include no horizon lock. Riding the
attitude keeps the chase in the cockpit's frame, so a view switch never changes how the world moves
about the player, and it has no singular pose. `--xr-chase=level` flies the unrolled form for a
side-by-side judgement at the headset: the same offset in a frame that keeps the nose's heading and
pitch and drops the roll (`XrMount.NoRoll`), so the horizon never tilts, the world pitches with the
nose, and the aircraft and the gun pipper on its nose axis keep the rig's angle apart. A heading-only
frame puts the pipper on the aircraft whenever the nose drops a few degrees. The unrolled frame
keeps its up on the sky's side, so past vertical flight, at the top of every loop, it rolls the view
half a turn in one frame; nose exactly vertical it takes the aircraft's own right axis. A loop passing
a little off vertical would spread that turn over a few frames, so within 20 deg of vertical the
frame holds its right axis (`XrMount.Unrolled`). Leaving that cone it snaps to the unrolled frame in
one frame, counted as a camera cut (`CameraController.Shot`), so the comfort fade covers it: once
going up a loop and once coming down.

Every jump of the origin (a view change, a respawn, a new static spot, a new watched aircraft, a
camera taken by another owner or handed back) raises `XrRig.Cut`, and the comfort fade lands it on a
black frame that clears over 0.3 s (`UI/Boards/ComfortQuads.cs`). The view keys and the flyby key wait
for black instead: the view darkens over 0.15 s and changes on the black frame, so the player never
sees the jump. The first flight frame after a load lands on black the same way.

### The gunsight under a headset

The sight is one glass polygon per interior, 0.41 m (Firebrand, Peacemaker) to 0.49 m (Brigand)
from the stereo interior's eye at the 0.04 mount, wearing one 128x128 texture in every airframe (`cockpit6`, the Warhawk's
`crosshair`, the same pixels). The texture holds the glass tint (alpha 38 of 255), the frame line on
its outermost texels, the black sight body along its bottom edge and the reticle: the ring, the cross,
the centre cross and the red index mark. Drawn at the glass's depth the reticle doubles when the eyes
converge on a distant target, and drawn at its authored size it fills the glass, so a tracked head cuts
it within 2 mm. A stereo interior therefore makes the sight a reflex sight (`Mech3/Scene/GunsightReticle.cs`).
The reticle leaves the glass and becomes a mark at infinity on the guns' line. The tint, the frame line
and the sight body stay on the glass at its depth. The flat cockpit keeps the authored reticle.

Which texels are reticle is read off the alpha: the texels off the tint by more than 6 levels group
8-connected (the ringing beside a line dips to alpha 26 against the tint's 38, so it joins the
reticle rather than the tint), and the reticle is the group at the centre plus every group clear of the second texel
ring; the frame corners and the sight body reach that ring. On the shipped texture that is 902
texels.

**The mark.** Each eye draws it in one direction, the aircraft's nose, whatever its place, so it has no
disparity and no head movement takes it off the guns. The authored cross stands up to 1.4 degrees off
that line (Balmoral 1.43, Hoplite 0.85, Peacemaker 0.59 from the authored eye), and the mark does not take
that over. The pipper card starts from the same nose line and adds the plane's own velocity, so in flight
the two can stand some tenths of a degree apart. The mark's ring has one angular radius on every airframe,
`GunsightReticle.RingDeg` (1.75 degrees, TUNE), against 3.75 to 9.84 at the authored size.

On the 128-texel texture the ring's half extents are 40.5 by 56 texels, the glass being wider than tall,
and the index mark's tip stands 1.1 ring radii from the centre. The cross meets at 65.5, 62.5. The clear
window, inside the frame line and above the sight body, reaches 62.5 by 59.75 texels to either side of
64, 61.25, and its corners are cut by a leg of 12 texels of the height.

**The eye box.** The mark is at full strength while the head's centre sees all of it inside the glass's
frame line and above the sight body. Its strength is one value for the whole mark and both eyes
(`GunsightReticle.Sight`), falling to nothing over the last `FadeM` (8 mm) of head movement before the
mark's edge reaches the frame line. So no line is ever cut, a head at the limit sees a steady part
strength, and a head far out loses the mark, as in a real reflex sight. The window is the head's, so an
eye half an IPD to the side can see the mark up to 32 mm past the glass's edge. The overlay takes no
depth test for that eye, which would otherwise lose a part of it behind a canopy frame.

At the authored glass and this ring the box is 5 mm up on the Kestrel and the Hoplite. The stereo
interior enlarges a stock glass about its foot (`GunsightReticle.FitStock`), frame line and sight body
with it, in steps of 0.05 until the mark stays whole 50 mm to either side and up from the seated eye.
`MaxGlassScale` (2.0, TUNE) bounds it: 1.5 leaves the Kestrel and the Hellhound 36 to 40 mm. A sight on
a post of its own (Hellhound, Kestrel, Peacemaker) also goes down the post for 20 mm of reach downward,
while one on the dash keeps its foot there. The Peacemaker's seated eye is 50 mm below the authored one,
where its guns' line passes under the authored glass, so its glass goes down past the post and hangs
before the coaming, above the compass.

Downward the box is short: 50 mm on the Warhawk alone, 8 to 38 mm on the rest. The dash stands right under
the glass, so a taller one gains nothing there. A pilot who settles lower than the seated eye by more than
that sees an empty glass until Recenter Headset puts the seated eye back at the head.

| | bhawk | pfighter | fury | warhawk | autogyro | avenger | balmoral | brigand | fbrand | kestrel | peacemaker |
|---|---|---|---|---|---|---|---|---|---|---|---|
| glass scale | 1.4 | 1.25 | 1.1 | 1.0 | 1.65 | 2.0 | 1.1 | 1.1 | 1.2 | 2.0 | 1.9 |
| glass lowered, mm | 0 | 0 | 0 | 0 | 0 | 20 | 0 | 0 | 0 | 19 | 59 |
| whole mark, head left / right, mm | 58 / 55 | 59 / 57 | 70 / 70 | 79 / 72 | 56 / 54 | 61 / 58 | 61 / 56 | 79 / 74 | 67 / 67 | 59 / 56 | 62 / 51 |
| whole mark, head up / down, mm | 52 / 14 | 50 / 19 | 51 / 33 | 59 / 51 | 51 / 14 | 52 / 20 | 53 / 17 | 56 / 38 | 53 / 24 | 50 / 19 | 53 / 8 |
| the same at the authored glass, left / right / up / down | 35 / 32 / 18 / 15 | 43 / 41 / 25 / 20 | 61 / 61 / 38 / 33 | 79 / 72 / 59 / 51 | 25 / 23 / 5 / 16 | 19 / 17 / 9 / 3 | 53 / 49 / 41 / 17 | 70 / 65 / 42 / 39 | 52 / 52 / 32 / 25 | 17 / 15 / 5 / 3 | none |

The movements are from the seated eye of `CSVM/data/vr_cockpits.json`, one axis at a time, and the
`hd-model-cockpit1-stereo` suite notes them on every run. The fit is made when the plane is built, so a
seat moved live in the tuning lab keeps the glass of the last build. The suite also draws the mark for
each eye at 24 head places to 100 mm on the Kestrel, Warhawk and Peacemaker: each picture is the seated
one times one strength, within 0.02 of full, and the two eyes' pictures are the same.

**Its light.** The lines are added to the scene in linear light, an illuminated reticle: the glass's own
blend lifts a grey line less than a level over a bright sky. The red index mark is the exception
(`GunsightReticle.IndexMark`, the 20 reticle texels at x 62-68, y 1-4 whose red leads green and blue by
more than 40). Added, it reads pink over sky and cloud, so the overlay blends premultiplied: the lines
keep alpha 0 and the mark covers the scene. At this size the texture is minified and its lines thin out.
`LineGain` (2.0, TUNE) raises the coverage of both. `EnhancedGain` (6.0, TUNE) takes back what AgX
compresses, so that over an empty sky the ring stands out at least as much as under Original.
Bloodhawk at a headset's density (`shot=left,eye=2048x1152`, 21 pixels a degree), frame 60, the ring's
lift over the scene beside it in Rec. 709 levels, and the index mark's four reddest pixels in sRGB:

| | ring lift, mean / 90th pct | index mark |
|---|---|---|
| Original, empty stage sky | 26 / 54 | 218, 82, 41 |
| Original, C1 haze | 23 / 46 | 217, 81, 33 |
| Enhanced, empty stage sky | 44 / 66 | 188, 97, 60 |
| Enhanced, C1 sea | 123 / 156 | 199, 99, 64 |

**A pack's glass.** A model pack's body cockpit places the glass by its rig pose in plane-frame metres,
and its overlay is built from the glass's corners carried to that pose (`CockpitTransplant.Carried`) and
read from the `cockpit_camera` marker. A body cockpit whose rig names no glass draws neither glass nor
mark. Inside `cockpit1` the overlay is built from the glass as the build drew it
(`GunsightReticle.Drawn`): a glass the rig's `gauges` table moved, one riding a moved assembly, and a
pack's surface named after the glass texture each carry it. A glass moved or reshaped so keeps its
author's place and size, as a body cockpit's always does, and its eye box is what that leaves. A glass the
guns' line passes through shows the mark on that line, so one crossed near its edge shows no whole mark
from the seat. One standing off it shows the mark where the authored eye sees the glass's own cross. At 0.45 m a glass under about 50 mm high never shows the mark at full strength, and one under
35 mm never shows it.

**Draw order.** The overlay shares the interior's blend priority (110) with the glass, and a lifted
interior stands every geometry at the world origin, so their sort depths tie below float32's step at
kilometres out. The renderer's order then moved whenever another transparent joined the frame: the
HUD panel's fully discarded quad moved the reticle's lines by up to 4 levels on 272 pixels of
a stereo cockpit golden 12.8 km out. `GunsightReticle.SortAfterGlassM` gives the overlay a sorting offset of its
own, which `XrCockpit` keeps on top of the lift's, so the reticle always draws after the glass and
every other interior transparent. It is the nearest blended surface on its rays, so last is the
right place. With the panel's quad drawn against left out of every camera, the reticle's region is
now identical in both shots; 8 pixels on the gauge faces still differ by one level, a tie among the
interior's other blended surfaces.

## Not resolved

- **The non-selectable modes (`1`, `2`, `3`, `4`) still have no friendly name or
  identity.** The player-view selector (`FUN_0042c210`) rejects all of them, so none is a
  player-selected view; they are internal/context camera poses. Modes `5`, `8` and `9` are settled:
  the **crash** cut, the **death camera** and the **flyby**, the three static cameras above.
- **What reads `instruments.zrd`.** Its seven gauge positions (z −17.5, x ±9) are not where the
  built `cockpit1` meshes put the same assemblies (z ≈ −10.6, x ±5.0), and no uniform scale maps one
  onto the other. The port reads the meshes.
