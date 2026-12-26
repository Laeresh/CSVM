# AI weapon employment: when an AI pulls the trigger, decoded from `crimson.exe`

Read out of the retail executable with Ghidra (static analysis of the shipped x86 build,
`crimson.exe`, `language x86:LE:32:default`), 2026-08-16, to settle the gun gates `AiGunner` had
inferred from authored data and to give the AI an ordnance trigger of its own (`AiRocketeer`).
Every claim names the function or address it came from; the data census names the file it counted.

This is the firing half of [`../aiPilot.md`](../aiPilot.md), which decodes what an AI *flies*:
target acquisition, steering, escort, crash avoidance. Nothing here is about steering. The authored
armament side is [`../../formats/vehicle.md`](../../formats/vehicle.md) (`weapons`), the weapon
definitions themselves are [`../../formats/weapons.md`](../../formats/weapons.md).

⚠ **None of this reaches turrets.** The weapon-slot vector is a vehicle field, and the shot routine
`FUN_004b6820` has exactly three callers, all vehicle paths: the world tick over the vehicle list
(`FUN_004897c0`), the player's trigger (`FUN_004881e0`) and the scripted fire command
(`FUN_004706f0`). Turrets are their own system (`D:\zipper\Crimson\turret.cpp`, classes `Turret`
and `TurretRate : TargetRate`) with their own entry into the projectile spawner `FUN_005aef40` and
their own authored rate model, `WEAPON.FIRE_RATE` redrawn `uniform(min, max)` after every shot
([`../../formats/turrets.md`](../../formats/turrets.md)). The projectile rate is independent of the
cannon sound: each shot refreshes one reusable `LOOPED` sound handle for 0.5 seconds, so a carried
turret's 0.4-second cadence sounds continuous while still emitting one projectile per interval.
The one crossing is the player's own gunner, whose weapon and rate window `FUN_004aab00` copies from
the player's weapon slot ([`../../formats/loadouts.md`](../../formats/loadouts.md), "Turrets").

## Contents

- [The weapon list, and who builds it](#the-weapon-list-and-who-builds-it)
  - [The wingman's fit](#the-wingmans-fit)
- [The `weapons` 5-tuple, decoded](#the-weapons-5-tuple-decoded)
- [The trigger routine](#the-trigger-routine)
- [The fire routine, and the aim gate](#the-fire-routine-and-the-aim-gate)
- [A gun round is judged as it leaves](#a-gun-round-is-judged-as-it-leaves)
- [`gun_pitch`/`gun_yaw` clamp the mount, they do not gate the shot](#gun_pitchgun_yaw-clamp-the-mount-they-do-not-gate-the-shot)
  - [A `mode ship` vehicle's mount](#a-mode-ship-vehicles-mount)
- [The specials](#the-specials)
- [What `AiGunner` runs](#what-aigunner-runs)
  - [A bot seat's torpedo lead](#a-bot-seats-torpedo-lead)
- [What the shipped data amounts to](#what-the-shipped-data-amounts-to)
- [Function map](#function-map)
- [Open](#open)

## The weapon list, and who builds it

Every vehicle carries one `std::vector` of 0x30-byte weapon slots at `+0x268`–`+0x270`
(begin/end/capacity), constructed empty (`FUN_004aff80` at `0x004b0072`). Guns and ordnance are the
same list; nothing separates them but a flag on the weapon def.

| Slot offset | Field |
|---|---|
| `+0x00` | weapon def pointer (flags live at def `+0x210`) |
| `+0x04` | numeric weapon id, parsed out of the `wep_NN` name (`0x004b5a1f`) |
| `+0x08` | rounds carried; decremented per shot, and the AI's only ammo bookkeeping |
| `+0x10` | next-ready timestamp, compared against the world clock `DAT_0071c470` |
| `+0x14` | refire interval, seconds; `+0x10` is set to now + this on every shot |
| `+0x18` | **minimum** engagement range, **squared** |
| `+0x1c` | **maximum** engagement range, **squared** |
| `+0x20`, `+0x24` | fire sound + its handle |
| `+0x28` | which gun mount fires it, an index into the per-mount array at `+0x2a0` |
| `+0x2c` | the trigger byte: set by the fire routine, consumed and cleared by the shot routine |

Two builders exist and they do not agree:

- **`FUN_004b59b0`** fills the list from the vehicle def's `weapons` block. It is called only from
  the def parser `FUN_00479240`, so **this is the path every AI aircraft, boat and truck takes**.
  Every field comes from the authored 5-tuple.
- **`FUN_00444300`** builds one slot from a weapon id with **hardcoded** numbers: 1 m minimum,
  900 m maximum, a 0.5 s gun interval (1.0 s for a single mount) and a **20 s ordnance interval**.
  Its only caller is `FUN_00443de0`, which rebuilds the vehicle named `wingman_1` from the hangar
  record ([The wingman's fit](#the-wingmans-fit)).

So the wingman flies the hangar pick on engine constants; every other AI flies its def's authored
data.

### The wingman's fit

`FUN_00443de0` is the in-mission weapon wiring. It runs at the tail of the player placement
`FUN_0047f1f0` (callers `FUN_00480480` and the hand-over callback `FUN_0047e080`), and only while
the `Network` flag `FUN_00440ad0` reads zero, so on every single-player spawn and respawn. After
wiring the player it looks up the vehicle named `wingman_1` by case-insensitive name
(`FUN_004aff10`, string at `0x006239fc`) and, when one exists:

- **clears its weapon list** (`FUN_004442a0`: end pointer back to begin, selection cleared), so
  the slots `FUN_004b59b0` built from the AI def's `weapons` block are discarded whatever they were;
- reads the wingman's plane record: the campaign profile's plane at index `DAT_0064b680` when the
  campaign flag `DAT_0071bb80` is 1, the Instant Action wingman record at `0x0064acc0` otherwise;
- for each of the four gun slots, resolves `FUN_00443d70(gun id, ammunition)` to
  `wep_{caliber + ammo}` ([`../../formats/saved-games.md`](../../formats/saved-games.md)). A slot
  whose turret bit (`0x10 << slot` of record `+0x84`) is set goes to the turret gunner lists at
  vehicle `+0x610`/`+0x620` through `FUN_004aab00`; every other slot is built by `FUN_00444300`
  with the slot's twin bit (`1 << slot`) as its third argument;
- for each of the eight pylon cells, resolves `FUN_004440f0(cell)` and builds it by
  `FUN_00444300` with the third argument 1.

`FUN_00444300` then fills the slot:

| Field | Gun, twin mount | Gun, single mount | Ordnance |
|---|---|---|---|
| rounds (`+0x08`) | `CLUSTER_SIZE` (weapon extension `+0x0c`, `FUN_004bad90`) | half of it, truncated (the float `0.5` at `0x006032e0`) | `CLUSTER_SIZE` |
| refire (`+0x14`) | 0.5 s | 1.0 s | 20 s (`0x41a00000`) |
| window (`+0x18`, `+0x1c`) | 1 m to 900 m (`0x3f800000`, `0x4945c100` = 900²) | same | same |

The AI's own gates then use these slots exactly as they use an authored one: the trigger routine
and the shot routine read no difference between a def slot and a wingman slot. Guns and ordnance
are still told apart by the weapon def's `CANNON` flag alone.

⚠ **The ordnance lookup formats `wep_%2d`, not `wep_%02d`** (`0x00623a08`), and the catalogue
lookup `FUN_005abfd0` is an exact string compare. Cells naming ids 0 to 4 (armour-piercing,
high-explosive, flak, sonic and flash rockets, `wep_05` to `wep_09`) format `wep_ 5` to `wep_ 9`,
find nothing, and build no slot. The gun ids are two digits and unaffected. Read statically, the
original's wingman therefore carries only rear flash, smoke, choker, beeper, seeker and torpedo
rounds, and none of the stock high-explosive load. **CSVM departs from this deliberately**: the
maintainer's ruling is that the wingman flies the fit picked for it in the hangar, so every picked
row binds, those five included.

CSVM's side is `Loadout.BindWingman`: the fit laid over the airframe's stock table and bound as a
player's, with the 1 to 900 m window on every slot and 20 s on every pylon. In a campaign the spawn
carrying a fit is the roster's `wingman_1` alone; an enemy on the same airframe carries none, and
its `weapons` block stays its only armament. Instant Action hands its one wingman fit to every
wingman of the flight, where the original rebuilds `wingman_1` only, and an unedited fit reaches
the spawn as none, so those wingmen keep the stock table's fit on the rocketeer's default gates.
`BindWingman` carries the 0.5 s and 1.0 s gun refire (`Loadout.WingmanGunRefireS`), and a single
mount takes the halved magazine through `GunSpec.Single`.

**An AI gun fires at its slot's refire, halved.** The shot routine `FUN_004b6820` sets the next
shot at now + `+0x14` and takes half an interval back off when the group's other barrel is live
([`../weaponFire.md`](../weaponFire.md)). Every vehicle constructor flags all eight barrel slots
(`0x004b0154`) and an AI never changes group from 0, whose barrels `FUN_00476250` binds to
`firepoint7` and `firepoint8` (`0x0047696b`). An AI with both therefore fires twice per refire: a
0.05 s tuple is a round every 0.025 s, and a stock wingman's 0.5 s a round every 0.25 s.
`Loadout.BindAi` binds the gun group to those two firepoints and carries the tuple refire, and
`FireControl` halves it for two muzzles. The shot routine runs once per tick, so the original
fires a 0.025 s gun at about 30 rounds/s at 30 or 60 fps where CSVM's accumulator fires 40.
The wiring's `Network` gate has no counterpart either: a
co-op host binds its pick and hands it to the guest, and both machines fly it. (The flag's other
reader, the failed roll's override, is a Dogfight bot seat's; see [What `AiGunner` runs](#what-aigunner-runs).)

## The `weapons` 5-tuple, decoded

`FUN_004b59b0` reads the tuple's elements at reader offsets `+0x14`, `+0x1c`, `+0x24`, `+0x2c` and
writes them to slot `+0x08`, `+0x14`, `+0x18`, `+0x1c`, squaring the last two
(`0x004b5a4b`–`0x004b5a78`). The tuple is therefore:

```
[weapon_id, rounds_carried, refire_interval_seconds, min_range_metres, max_range_metres]
```

This settles the two fields [`../../formats/vehicle.md`](../../formats/vehicle.md) recorded as
unread. The reading is confirmed by the gun rows, which are only sensible one way round: every AI
gun entry is `0.05`–`0.08` s between rounds over `1`–`900` m, which is a machine gun; read the other
way it would be a weapon with a 1-metre minimum range firing every 900 seconds.

⚠ **Five base defs author the interval and the minimum range transposed against every other def.**
`firebrand`, `bloodhawk`, `brigand`, `fury` and `autogyro` author `200, 30` where all 25 militia
variants author `30, 200`, a 200-second refire at a 30 m minimum against a 30-second refire at a
200 m minimum. The reader does not care which looks intentional; it takes element 3 as the interval
in every case. Treat it as shipped data, not as a bug to correct.

## The trigger routine

`FUN_0041f420` is the AI's fire decision. It does not spawn anything: it selects a weapon and sets
trigger bytes. It is called from all three AI behaviours (the per-frame update `FUN_0041c270`
(`0x0041c348`), pursue `FUN_0041d9f0` (`0x0041e5a1`) and the escort law `FUN_0041e760`
(`0x0041eff4`)), and **all three pass `(1, 1)`**, the two class-enable arguments, so neither guns
nor ordnance are ever suppressed at the call site.

In the pursue task the pilot's mode decides nothing but the way there. `FUN_0041d9f0` runs the solver
and this routine after its engagement (mode 0), its maneuver executor (1), its climb-out (3) and a
stun (4) alike. The danger-zone approach (2) returns ahead of both (`FUN_004216e0`), and the rail run
(5) never reaches the brain. A recording of the running original shows the same: a plane fires 2.85
rounds per second in mode 0 and 0.5 to 0.9 in a maneuver, where the gates below rarely pass.
`AiWeaponsDrive` shoots in pursue, evade and an evasive maneuver, and holds fire in the climb-out and
the stun, which is the remake's own.

Gates, in the order the function applies them:

1. **Quick draw.** Only when the shooter's own `mode` is `jet` or `wingman` *and* the target is a
   vehicle of the same two classes: `|dot(unit separation, target forward)|` must be at or above
   the shooter's `+0x960`. Below it the function returns immediately and nothing fires. That is the
   `Cannot shoot at target, quick draw...` debug string at `0x006204b8`. `+0x960` is
   `cos(quick_draw_angle)` at the pilot's rating, built at spawn (`0x0047cf68`).
2. **Target validity.** The target's virtual at vtable `+0x14` aborts the whole walk.
3. Then, per weapon slot, in list order:
   - rounds carried above zero;
   - **class**: a `CANNON` weapon (def flag bit `0x40`) is considered only if no cannon has been
     considered yet this pass (**one gun per pass, the first in the list**). A non-cannon (ordnance)
     weapon is considered only when its slot cooldown `+0x10` has expired;
   - **zeppelin match**: a `DAMAGES_ZEPPELIN` weapon (bit `0x1000`) is offered **only** against a
     gasbag, and a weapon without that bit **only** against a non-gasbag. The gasbag test is the
     target's vtable `+0x1c`, the same virtual the acquisition's gasbag admission uses
     ([`../aiPilot.md`](../aiPilot.md#the-gasbag-gate-is-ordnance-checked-at-admission));
   - **range window**: squared separation inside `[+0x18, +0x1c]`.
4. A slot that passes becomes the vehicle's **selected weapon** (`FUN_004b20d0` writes `+0x950`,
   the same field the player's HUD weapon gauges read). Ordnance always takes the selection;
   a cannon takes it only if no ordnance has taken it this pass.
5. If the slot's cooldown has also expired, its trigger byte `+0x2c` is set, and the pilot voice
   line `0x0e` plays when the target is the player (`FUN_004afd00`).

⚠ **The gun's cooldown is checked at step 5, the ordnance's at step 3.** A gun off cooldown is still
selected and still drives the aim. An ordnance weapon off cooldown is invisible to the whole
routine: it cannot select, and it cannot suppress the gun's selection.

## The fire routine, and the aim gate

`FUN_004b6820` walks the same list, acts on set trigger bytes, and is where the shot actually leaves.
For anything that is not the player it applies an **aim-quality gate** against the mount's own
aim quality (per-mount field `+0xa4`, written by the mount aim update `FUN_004b7670`, below):

| Weapon class | Required aim | Half-angle |
|---|---|---|
| ordnance (no `CANNON` bit) | `≥ 0.9962` | 5° |
| gun (`CANNON`) | `≥ 0.9848` | 10° |

Miss the gate and the trigger byte is cleared without firing. The zeppelin match is re-checked here
(`0x004b6935`), so it holds at both ends.

Then, still before the shot:

- **Ordnance carries a vehicle-wide lockout.** Slot `+0x14` is written both to the slot's own
  `+0x10` and, for ordnance only, to the vehicle's `+0xec`. While `+0xec` is in the future **no
  ordnance of any kind fires**, so a plane carrying two rocket types cannot alternate them.
- **Ordnance is rolled for.** For an AI (never the player) in `mode` `jet` or `wingman`, a uniform
  draw must come in at or under the vehicle's `+0x964`, which is `quick_draw_chance` at the pilot's
  rating (`0x0047cf8b`, interpolated `(max − min) × rating ÷ 9 + min` like every other skill).
  Fail it and the launch is skipped entirely (`0x004b6b59`). **This is `quick_draw_chance`'s only
  consumer**, the per-launch ordnance dice, not a gun modifier.
- ⚠ **Both cooldowns are stamped before the dice are thrown.** The slot's next-ready `+0x10` is
  written at `0x004b6b36` and the vehicle-wide `+0xec` at `0x004b6b3b`, and only then does control
  reach the roll at `0x004b6b59`. A failed roll therefore does not retry on the next frame: it has
  already spent the full refire interval, and the AI waits the whole 30 seconds out before it gets
  another attempt. This is what makes ordnance rare rather than constant. Read the other way round,
  a 0.05 chance re-rolled every frame fires within a third of a second at 60 Hz.
  The draw is `rand()` scaled by the float at `0x00603598`, `0x38000100` = `1/32767`, so it is
  uniform on `[0, 1]`; the comparison at `0x004b6b77` takes the C0 and C3 flags together, so the
  pass is **at or under**, inclusive. The two skips are read off the same site: the shooter is
  compared against the player pointer `DAT_0071c298` at `0x004b6b41` and jumps past the roll when
  they match, and the `mode` at `+0x67c` must be `0` or `4` for the roll to run at all, every other
  mode firing unrolled.
- **The failed roll has an override, and it is the `Network` flag.** Only on a failed roll does
  control reach `0x004b6b84`, which calls `FUN_00440ad0`, a one-line read of `DAT_0064f750`. That
  global is the config entry named `Network`, registered by the settings loader `FUN_0043fb50` at
  `0x00440247` and defaulted to zero twice, at registration and again at the loader's tail. Zero
  abandons the launch: it jumps to `0x004b6ea7`, which advances the slot cursor by `0x30` and loops
  back to `0x004b685a`, the next weapon slot. Non-zero fires the round anyway. **In a single-player
  session the roll is therefore the gate, unconditionally**, and the override belongs to networked
  play, where the launch is decided elsewhere rather than locally.
- Guns are subject to neither.

The lead solution both classes consume is `FUN_0041afe0`, per mount. It writes the desired direction
to mount `+0x78` and a has-solution flag to `+0x84`; with no solution the mount is pointed at the
vehicle's own reversed forward axis instead.

**It solves each round in the frame that round flies in, and the branch is the weapon, not the
weapon class.** The test at `0x0041b099` is `CANNON` (extension `+0x210`, bit `0x40`) and the one at
`0x0041b0a2` is `ACCELERATION` (weapon `+0x38`) against zero:

| Branch | Solver | Round speed | Target velocity |
|---|---|---|---|
| `ACCELERATION` non-zero, not `CANNON` (`0x0041b0f7`) | `FUN_00462ce0` | from rest, `ACCELERATION` m/s² up to `VELOCITY` | relative to the launcher |
| `ACCELERATION` zero, not `CANNON` (`0x0041b276`) | `FUN_00460e30` | `VELOCITY` (`+0x2c`), constant | the target's own, in world space |
| `CANNON` (`0x0041b330`) | `FUN_00460e30` | `VELOCITY` (`+0x2c`), constant | relative to the launcher |

That matches what each round actually does: a motor round leaves at its launcher's speed and climbs
to `VELOCITY` above it, so its lead is a launcher-frame problem over the motor's ramp, while a round
without a motor is seeded at `VELOCITY` in world space and is led on the target's world velocity.
`FUN_00462ce0` roots a polynomial for the intercept time and returns the direction as the lead
vector divided by the path the round has flown by then, `0.5·a·t²` inside the ramp and
`VELOCITY·t − VELOCITY²/(2a)` past it. The predicted impact point the caller stores at mount
`+0x88`–`+0x90` carries the launcher's own velocity for the two launcher-frame branches and not for
the world-frame one. Nothing here consults `LOCK_ON`, so a dumbfire round that does inherit its
launcher's velocity for `LOCK_ON` seconds is still led as though it never did.

The two branches are far apart at the shipped numbers, which is why collapsing them onto one solver
is not an option. `wep_04` authors `VELOCITY` 450 m/s off an `ACCELERATION` of 150 m/s², so the
round needs three seconds to reach its cap; a 600 m shot at a target crossing at 100 m/s leads about
26.5° through the ramp solver and about 12.8° through the constant-speed one. `AiRocketeer` takes
the branch per pylon on the pylon's own weapon, and `AiGunner` keeps the relative-frame
constant-speed solve, which is the `CANNON` row above.

## A gun round is judged as it leaves

Two more things happen in `FUN_004b6820` before an AI vehicle's gun round exists. Both apply to a
`CANNON` weapon whose shooter is not the player, flies in `mode` `jet` or `wingman`, and has byte
`+0xf8` clear.

**The line of fire.** If the target object's recheck time has passed (`FUN_004a5710`),
`FUN_004a5850` casts a segment from the shooter's position to the predicted intercept (mount `+0x88`),
with the shooter's and the target's own nodes switched off. Any other node carrying `ACTIVE` and the
intersect bit blocks it, terrain and third aircraft included. The verdict goes to the target object's
`+0xc` and stands 3.0 s. A blocked verdict clears the trigger byte, so no round leaves until a later
cast finds the line clear. This test covers every target, the player included.

**The verdict on the shot.** When the target's is-player virtual (`+0x38`) reads false, the round is
decided here, and the pool only plays it out
([`../ordnanceTypes.md`](../ordnanceTypes.md#what-a-round-collides-with)):

1. `D²` is the squared distance from the shooter's position to the predicted intercept
   (`FUN_00538880`), or `FLT_MAX` when the mount has no solution.
2. `FUN_004b6530` scatters the mount's **clamped** aim (`+0x3c`) by the dead-eye angle (vehicle
   `+0x95c`) and returns the cosine between the scattered direction and the **unclamped** lead
   (mount `+0x78`). The angle the traverse clamp gave away therefore counts against the shot.
3. `r²` comes from the target's virtual at `+0x40`. The round misses when that cosine is below
   `sqrt(D² / (r² + D²))`, which is when it would pass outside a sphere of radius `r` at the intercept.
   A miss stores `FLT_MAX` as its landing distance, a hit stores `D²`.
4. The hit record is fixed at the shot: the point is the predicted intercept, the normal `(0, -1, 0)`,
   the surface 0 (`default`), and the node the target's `healthy` node. The damage reaches the target
   wherever it has flown by then.

**The barrels converge on the intercept.** The mount holds one aim, but the aim belongs to the one
barrel that fires next. `FUN_004b7bf0` is the mount's muzzle routine. For a mount with no `turret` and
no `gun` node, which is every aeroplane's, it returns the world position of the barrel the group's
toggle names (vehicle `+0x3a4 + (group·2 + toggle)·0x24`, `0x004b7d51` to `0x004b7e3f`).
`FUN_0041afe0` calls it at `0x0041b08a` and solves the lead `+0x78` from that point. In one world tick
`FUN_004897c0` runs the solver, the mount update `FUN_004b7670` and then `FUN_004b6820`, which fires
that same barrel and flips the toggle only afterwards (`0x004b6d35`). Each round is therefore led and
clamped from its own barrel, and a twin mount does not straddle a narrow fuselage.

**This holds for a round at the player too.** `FUN_004b6820` calls `FUN_004b6530` for every AI gun
round, and the is-player virtual decides only what happens to the verdict. A swept round therefore
leaves along the same clamped and scattered direction as a judged one, and a lead outside the traverse
costs a round at the player its residual, up to the 10 degrees the gate allows. The lead is a
direction in the launcher's frame (`0x0041b330`), and the round adds the launcher's velocity to it.
⚠ Do not aim a round at the world intercept (`+0x88`) from the muzzle. That direction already carries
the launcher's velocity, and the round would carry it twice.

| Target class | vtable | is-player | `r²` |
|---|---|---|---|
| vehicle | `0x0060886c` | `0x004a5b70`, true for the player alone | `0x004a5dc0`: the square of the `healthy` node's radius, `+0x6c`, or 225 with no such node |
| turret | `0x006088cc` | `0x004a5b60`, always false | 225 (the float at `0x00608860`) |
| mission structure, gas bags included | `0x0060364c` | `0x004a5b60`, always false | 225 |
| `TARGETABLE` round in flight, a torpedo | `0x00608920` | `0x004a5b60`, always false | 225 |

The vehicle radius is half the diagonal of the `healthy` node's stored box, taken **after** the node's
eight corners are turned into world space (`FUN_004cd9d0`, then `FUN_004d8bd0`). It grows as the
target banks or pitches, because the world-axis box round a turned box is larger. The root is not a
true one: `FUN_004d8bd0` takes it with integer arithmetic on the float's bits, `(bits >> 1) +
0x1fc00000` (`0x004d8cd4`), which reads between 0 and 6 % long. In level flight, metres:

| Airframe | radius | Airframe | radius |
|---|---|---|---|
| Hoplite | 4.89 | Avenger | 9.27 |
| Fury | 6.83 | Kestrel | 10.04 |
| Brigand | 6.86 | Peacemaker | 10.11 |
| Devastator | 7.43 | Firebrand | 11.68 |
| Bloodhawk | 7.90 | Warhawk | 12.57 |
| | | Balmoral | 16.27 |

A `patrolboat` facing along a world axis reads 9.34 m and a `t_truck` 4.56 m. Turned between the axes they
read up to 11.9 m and 5.9 m, because the box round them grows.

The scatter is uniform in its angle, so the share of rounds that land is that angle over the dead-eye
angle: a rating 4 pilot (2.87°) hits a level Fury with 68 % of its rounds at 200 m and 34 % at 400 m.

**CSVM.** `AiGunner.JudgeOnSphere` and `ShotDirection` hold steps 1 to 4 against an aircraft no person
flies, a patrol boat, a truck, a turret, a structure and a gas bag. `AiWeaponsDrive` runs the line of
fire first, and holds the guns on it against every person's aircraft too. A patrol boat's or a truck's
own gun takes no line test, as in the original, and fires into whatever stands in its way.
`FlightController.SphereHalfBox` carries the box of the airframe's AI model, on a bot seat too, and
`SurfaceVehicle.SphereHalfBox` the box of the hull's model. ⚠ Do not
judge a round without the line test: it is the only thing that keeps computer pilots from shooting
through a hill. What differs:

- Rounds at a `TARGETABLE` round in flight are swept, and take no line test.
- So are a stunt race bot's, at any target. Races are a remake-only mode.
- The struck part is the hull nearest the intercept. The original's walk from the `healthy` node
  matches no part and falls through to the same nearest-part rule (`FUN_004b3aa0`), but it measures to
  the parts' nodes. Only a zoned ledger, a bot seat's or a bought plane's, can tell the two apart.
- In a network session the machine that flies the shooter judges the round. The fire message carries
  the landing distance in 4 m steps and names no target. Another machine's copy bursts on its own path
  once it has flown that far, so its burst stands off the intercept by the scatter and the muzzle's offset.

What a player sees follows the original: a tracer that was judged a miss passes through hills and
aircraft to the end of its range, and one that was judged a hit bursts at the point the target was
expected at, even if the target has turned away.

## `gun_pitch`/`gun_yaw` clamp the mount, they do not gate the shot

The aim quality the gate reads is produced by `FUN_004b7670`, the per-mount aim update run from the
world tick over the vehicle list (`FUN_004897c0`), and it is where the airframe's authored gun
limits are spent.

`gun_pitch` and `gun_yaw` are parsed as min/max pairs by `FUN_00479240` (`0x004798c0`, `0x004798fa`),
each multiplied by the degrees-to-radians double at `0x006040e8` and stored to vehicle def `+0x20`,
`+0x24` (pitch) and `+0x28`, `+0x2c` (yaw). `FUN_00476250` copies the four values onto the gun
mount's `+0x94`, `+0x98`, `+0x9c`, `+0xa0` at spawn. Nothing else reads them.

**Every vehicle gets that mount, authored limits or not.** `FUN_00476250` first pushes one mount per
entry in the def's turret list (`def+0x144` to `def+0x148`), then pushes the main gun mount
unconditionally. It resolves `turret` and `gun` by recursive name search from the vehicle root
(`FUN_004761c0`, depth-first over the child array at `+0x5c`, last child first) and the muzzle as
`firepoint` under the `gun` node, read by `FUN_004d1cc0`. The two fallbacks: a `gun` node carrying
no `firepoint` puts the muzzle at the literal `(0, 0, -1)`, and no `gun` node at all leaves it at
the vehicle origin. A def that authors no `gun_pitch` and no `gun_yaw` therefore still has a mount,
and since `FUN_004b7670` clamps only an axis whose min differs from its max, **that mount takes no
per-axis clamp**. What happens instead depends on whether the mount is animated, which is the next
section: an aeroplane's is not, a hull's is.

`FUN_004b7670` rotates the desired lead direction into the vehicle frame and then, **for each axis
whose min differs from its max**, decomposes to pitch `atan2(y, sqrt(x^2 + z^2))` and yaw
`atan2(-x, -z)`, clamps the angle into its band and rebuilds a direction from the clamped pair. That
becomes the mount's actual aim (`+0x48`–`+0x50`). An axis authoring min equal to max is not clamped
at all. Then, at `0x004b78c9`:

```
mount +0xa4 = dot(actual mount aim, desired lead direction)
```

So a lead outside the limits does not forbid the shot; it lowers `+0xa4` by the angle the clamp had
to give away, and the shot survives while that residual stays inside the class threshold above. With
the `[-11, 11]` every AI aircraft authors, a lead 20 degrees off the nose clamps to 11, leaves a
9-degree residual, and `cos 9 = 0.9877` clears the gun's `0.9848`. The employable cone is therefore
about the authored limit plus 10 degrees per axis, not the authored limit.

An animated mount slews toward the clamped direction through `FUN_00460840` rather than snapping to
it, so its `+0xa4` also carries however far the mount still has to travel. The branch needs **both**
`+0x34` and `+0x38` non-zero (`0x004b76a3`); a mount missing either reaches the clamped direction in
the same frame.

**Every vehicle carries exactly one mount, and it is the one the ordnance fires from.**
`FUN_00476250` pushes one mount per entry of the def's `guns` vector (`def+0x144`–`+0x148`) and then
the main gun mount, but **no shipped def authors a `guns` key** (the parser token at `0x00627de8`;
zero occurrences in `vehicle.zrd.json`), so that first loop never runs. `FUN_004b59b0` writes mount
index `0` into every authored slot's `+0x28`, gun and ordnance alike, so every shot on every vehicle
leaves the main gun mount. The `turrets` block's `firstp`/`thirdp` lists are a different vector
(`def+0x1c4` and `def+0x1d4`, parsed at `0x00479c3d`) belonging to the `Turret` system, and never
reach this mount.

**Census: no shipped AIRFRAME animates that mount.** `+0x34` and `+0x38` are node pointers resolved
by name at spawn rather than authored numbers: `FUN_00476250` fills them from a recursive search of
the vehicle's model for the literal names `turret` and `gun` (`FUN_004761c0`, a full `strcmp` from
the model root). No plane model carries either name. Across all 3317 nodes of
`extracted/planes/nodes.json`, which covers every player and AI airframe, nothing is named `turret`
or `gun`, nothing even begins with `turret`, and the only `gun` prefix is the cockpit's `gungauge`.
The five turret airframes' barrels are `hturret`/`hgun`, `brigturret`, `bturret0`…`3` and
`bgun0`…`3`, which match neither lookup, and their `pylon1`…`pylon8` hardpoints are the same
mesh-less `model_index -1` markers the player planes use. So every aeroplane's mount is the fixed
case, and **the original's own rocket body does not track the aim either**: it hangs on its pylon
unmoved while the round leaves along the mount's clamped direction. ⚠ The census covers airframes
only. The two SURFACE defs do carry both nodes (`patrolboat > healthy > turret > gun > firepoint` in
every chapter's gamez), and take the branch below.

### A `mode ship` vehicle's mount

`patrolboat` and `t_truck` carry the full chain in every chapter's gamez,
`patrolboat > healthy > turret > gun > firepoint` and `t_truck > healthy > l1 > turret > gun >
firepoint` — so `+0x34` and `+0x38` are both set and **the mount is the animated case**. Neither def
authors `gun_pitch` or `gun_yaw`, which puts them on the one path where an unclamped mount is still
bounded, at `0x004b7?`:

- the desired direction's `y` in the vehicle frame is pinned to at most **`0.5`** and at least
  **`-0.2588`** by `FUN_004b7e70`, which writes the bound into `y` and rescales `x` and `z` to keep
  the vector unit. That is **30 degrees of elevation and 15 of depression**, and the azimuth is
  untouched: yaw is unrestricted, so a hull traverses the full circle. ⚠ The two literals are
  unrelated numbers, not a `±` pair;
- the aim then slews toward the guarded direction at **`4.0` per second** (`FUN_00460840`, which
  snaps whole once one frame covers `dt × rate ≥ 1`, so at or past 0.25 s). The interpolation is
  `FUN_00538d70`: a plain lerp while the two directions are within `0.96`, a slerp through the angle
  between them otherwise, and a swept `pi × t` about a perpendicular when they oppose;
- `+0xa4` is then `dot(actual, desired)` against the **raw** desired direction, so the guard's
  give-away and the slew's remaining travel are both charged to the shot. A hull swinging onto a new
  bearing holds fire until it is within the gun's `0.9848`, and a target more than 10 degrees above
  the elevation ceiling cannot be shot at all;
- `FUN_004b7590` writes the resulting aim back onto the `gun` and `turret` nodes, so the barrel a
  player sees is the barrel that shoots.

⚠ **So "a boat aims freely" is wrong.** It has no authored band, which is not the same as no band.

## The specials

Three shipped ordnance types are not "launch at the target ahead", and the engine handles them in
the same two routines:

- **`REAR` (def flag `0x20000`, `0x004ba7dd`; `wep_13`, the smoke screen).** `FUN_004b6820` negates
  the mount's aim value and requires the vehicle's *being-pursued* byte `+0xba` to be set. A
  rear-firing weapon is used only while something is on the AI's tail, and it is aimed at what is
  behind.
- **`FLASH` (`wep_09`, `wep_15`) and `TANGLER` (`wep_12`).** These take the ordinary ordnance path:
  they carry no `DAMAGES_ZEPPELIN` bit, so they are used against aircraft, under the same 5° aim
  gate, the same lockout and the same `quick_draw_chance` roll.
- **`TORPEDO`/`TARGETABLE` (`wep_14`).** It carries `DAMAGES_ZEPPELIN`, so by the zeppelin match it
  is fired **only** at a gasbag, never at an aircraft, despite the Black Hat Warhawk carrying eight
  of them with the shortest refire in the game.

## What `AiGunner` runs

`AiGunner.Solve` holds the gun path in this order: the quick-draw cosine, the squared engagement
window against the separation itself, then the traverse clamp and the residual it leaves against
`0.9848`. `MinRangeM`/`MaxRangeM` carry the shipped 1 to 900 m for a slot whose fit authored no
window of its own, and the def's own `weapons` tuple supplies one where it does; the clamp runs
through `TurretController.LocalDir`, the same clamp-then-cone the turret gunners use. The gates are read
from the middle of the gun group's muzzles, and `ShotDirection` then leads and clamps each round from its
own muzzle, whoever the target is. The line of fire and the sphere follow, the first against any target
but a round in flight, the second against any but that and a person
([above](#a-gun-round-is-judged-as-it-leaves)).

`AiWeaponsDrive` holds the gun at a gas bag its rounds cannot damage, the original's zeppelin match
(`0x004b692d`). It asks `ZeppelinDamage.MayDamageGasbag`, so the bag's armor grade decides and not the
`DAMAGES_ZEPPELIN` bit alone. On an original hull the two agree, and no shipped gun fires. A bag that
belongs to no hull carries no grade and counts as an original hull's.

Three things here have no counterpart on our side. The quick draw's aircraft-against-aircraft condition reads the target's facing axis, which a turret and a structure report as zero, so for
those two classes it passes rather than being tested. Of the aim gate's two skips, the player's holds by construction
(neither `AiGunner` nor `AiRocketeer` runs for a human pilot, and a human's rocket leaves through
`FireControl` with no aim gate at all), while the `+0xf8` vehicle byte is not modelled. The `REAR`
handling belongs to the smoke screen and is a separate item.

`AiRocketeer` runs the ordnance path: the quick-draw cone gating the whole pass, then per pylon the
armed check, the two-sided `DAMAGES_ZEPPELIN` match, the squared band and the clamp-then-residual
against `0.9962`, then the vehicle-wide lockout stamped ahead of the `quick_draw_chance` roll. It
holds no target of its own, mirroring the original's single validated target across the whole weapon
walk. One divergence is deliberate: it does not arbitrate the weapon selection against the gun (our
two classes share no mount and no aim vector, so there is nothing to arbitrate). The mounted body
staying fixed to the pylon while the round leaves along the clamped aim is not a divergence at all
(above, "Census: no shipped airframe animates that mount"): the original's own mount is the fixed
case for every shipped ordnance pylon, so it does not move either.

**A Dogfight bot seat launches on the original's networked wingman rules.** The original has no
bot, so a bot seat (network or local) takes the two decoded rules nearest its case, both set by
`AiFlightAssembler.ArmSeatPilot`. It flies a hangar fit, its plane's stock one, so it takes the
wingman rule (`AiRocketeer.UseWingmanRule`): the `FUN_00444300` literals, 1 to 900 m and 20 s
(`Loadout.WingmanMinRangeM`, `WingmanMaxRangeM`, `WingmanOrdnanceRefireS`), standing over any
window or interval a pylon carries. A Dogfight is the original's networked mode, so a failed roll
launches anyway (`AiRocketeer.FiresOnFailedRoll`, the `Network` override at `0x004b6b84`); the
lockout is still stamped first and the dice are still drawn. A bot in `Pursue` with its target in
the band, inside the quick-draw cone and within 5° of the lead therefore launches once per 20 s,
at most three rockets a minute at every tier, where the roll on the 30 s fallback allowed one
attempt per 30 s at 0.05 to 0.44. Every other AI keeps the roll and its def's tuple or the 30 s and 200 to
800 m fallback: the campaign's and Instant Action's wingmen, enemies and world AI are armed by
`PreparePilot` alone and never pass through `ArmSeatPilot`. The remake's own firing hold in
a climb-out and a stun (`AiWeaponsDrive`) applies to a bot as to every AI.

The match's zeppelin side is flown. The acquisition offers a gasbag to a pilot whose
`DAMAGES_ZEPPELIN` ordnance can launch now and hands the identity to `Solve`, and an AI aeroplane
flies its def's own fit, so the Black Hat Warhawk's eight `wep_14` torpedoes reach a pylon walk
against the Pandora's gasbags. The `warhawk-torpedo-run` suite flies the whole run.

`SurfaceGunner` runs the hull's own version, and shares less with `AiGunner` than it looks: the lead
solver and the `0.9848` threshold, and nothing else. It applies no quick draw, because that gate
reads the shooter's own mode and a `ship` never satisfies it; it has no pursue gate, because the
class is never promoted to pursue; and its mount is `SurfaceGunMount`, the guarded-and-slewed one
above rather than the aeroplane's traverse clamp. Its acquisition ranks with the non-`jet` scorer and
holds a target for the hardcoded 20 s. The live half is the `surface-vehicle-guns` suite.

⚠ **A pass affords about one roll.** The torpedo's authored band is 350 to 800 m and an attacking
Warhawk crosses it at roughly 95 m/s, so the 5 s refire allows a single `quick_draw_chance` draw
per approach, 0.31 at rating 6. A mission flight showing no torpedo from a flight of Warhawks is
the expected tail of that, not a closed gate.

### A bot seat's torpedo lead

A remake-only rule: the original seats no bots, so nothing binds how one flies a torpedo run. Under
the decoded law, pursuit of a structure sets `gunLead`, so the nose follows an 860 m/s firing
solution (`FUN_0041b560`, [../aiControlLaw.md](../aiControlLaw.md)), and the torpedo leaves the main
gun mount clamped to the ±11° gun limits within the `0.9962` residual (`FUN_004b7670`). A 60 m/s
`wep_14` against a hull crossing at 30 m/s needs up to 30° of lead, so that launch waits until the
approach angle shrinks it, and comes close.

A bot seat (`FlightController.IsBotSeat`) steers on the torpedo's own lead instead. While its fit has
a pylon that passes the gasbag gate, the host sets `AiPilot.TorpedoLeadSpeed` to the `VELOCITY` of
the first such pylon (`GunnerAcquisition.ReadyGasbagPylon`, the same walk the gate runs). Pursuing a
gas bag, the law then solves that round's lead against the bag's world velocity, the frame the
rocketeer leads a motorless round in. The residual closes from any angle, and the launch comes as
soon as the band, the quick-draw cone and the reach hold below allow. The rocketeer takes the first pylon that clears its
own walk, which is that same pylon whenever every gasbag pylon carries one weapon, as every shipped
fit does; a fit with two `DAMAGES_ZEPPELIN` weapons of different speeds could steer on one and fire
the other. The gate keeps its decoded numbers, and the rule does not vary with skill. Every AI off a bot
seat, the campaign's and Instant Action's included, keeps the decoded law. The `bot-torpedo-lead`
suite pins both sides.

The rule only steers a bot that is pursuing. A bot seat holds its attack dwell while a turret or
structure quarry lies beyond the band's 900 m edge (docs/org/aiPilot.md, "What CSVM ports of the
dwell and the leash"), so that clock does not end a Zeppelin vs Zeppelin bot's approach from far off.
The 1200 m return leash still can: a bot whose chase began more than about 2100 m out turns back once
and attacks again from nearer.

A bot seat also holds a `DAMAGES_ZEPPELIN` launch until the predicted intercept is in reach, a
remake-only rule (`AiRocketeer.IsBotSeat`). The intercept is the rocketeer's own lead solve against
the target's world velocity, and its path, `VELOCITY` times the solved flight time, must lie within
`AiRocketeer.ReachFraction` (0.75) of the round's `RANGE`, 900 m for `wep_14`. The quarter left is for
a hull that turns off the straight-line prediction; a gun's hits spend a round's health, never its
range. A round with a motor reports no flight time and is not held, and no shipped
`DAMAGES_ZEPPELIN` weapon has one. Every AI off a bot seat keeps the decoded gates.

A round that clears the hold can still miss. A hull that turns at a route node during the round's flight
leaves the predicted point, and no constant-velocity lead or range margin sees that turn coming.

## What the shipped data amounts to

Census of all 39 `weapons` blocks in `extracted/zrdr/vehicle.zrd.json`
(`analysis/ai-ordnance-census/`; the `player_airplane` block is the 39-id buyable catalogue, not a
loadout, and is excluded):

- Every AI aircraft def carries exactly one gun (`wep_00`/`130`/`140`, 8000–9000 rounds, 0.05–0.08 s,
  1–900 m) and, except `devastator`, `bswingman` and `wingman`, one or two ordnance entries.
- Ordnance counts are 2–8 rounds. Refire is 30 s on the militia variants, 200 s on the five base
  defs, and 5 s for the Black Hat Warhawk's torpedo. Minimum range is 200 m (30 m on those base
  defs, 350 m for the torpedo); maximum is 800 m throughout.
- Ten distinct ordnance ids are flown: `wep_04`–`09`, `12`–`15`. Six militias carry a `wep_05` AP
  rocket, four a `wep_06` HE rocket, five the `wep_12` choker; the flash, flare, smoke and torpedo
  are one or two militias each.
- `patrolboat` and `t_truck` carry a single `wep_29` at 0.3 s over 1–500 m, and no ordnance.

Multiply it out and an ordinary militia fighter launches at most one rocket per 30 s, only inside
200–800 m, only with the nose within 5° of the lead point, and only when a `quick_draw_chance` roll
passes (0.05 at rating 1, 0.44 at rating 9 against the shipped table). Rare by construction, and
rarer still for the 89 mook blocks whose only authored skill is `dead_eye 1`.

## Function map

| Address | What |
|---|---|
| `FUN_0041f420` | the AI fire decision: gates, weapon selection, sets trigger bytes |
| `FUN_004b6820` | the shot routine: aim gate, ordnance lockout and dice, spawns the round |
| `FUN_004a5710` / `FUN_004a5850` | the target object's line-of-fire recheck, and the cast it makes |
| `FUN_004b6530` | the round's direction: the player's aim assist, or an AI mount's clamped aim scattered by the dead eye |
| `FUN_004a5dc0` | a target vehicle's squared sphere radius, from its `healthy` node |
| `FUN_004d8bd0` | eight world corners to a box centre and an approximate half diagonal |
| `FUN_005b03f0` | the pool's hit test, which lands or passes a judged round ([`../ordnanceTypes.md`](../ordnanceTypes.md)) |
| `FUN_004b59b0` | builds a vehicle's weapon slots from the def's `weapons` 5-tuples |
| `FUN_00444300` | builds one wingman slot with hardcoded ranges/intervals |
| `FUN_00443de0` | the in-mission weapon wiring: the player, then `wingman_1` rebuilt from its plane record |
| `FUN_00443d70` | a gun slot's id and ammunition to its weapon number |
| `FUN_004440f0` | a pylon cell's ordnance id to its weapon number |
| `FUN_0047f1f0` | the player placement whose tail runs the wiring when `Network` is zero |
| `FUN_004b20d0` | selects the current weapon (`+0x950`); refreshes the HUD when it is the player |
| `FUN_0041afe0` | the per-mount lead solver: writes the desired direction `+0x78` and the has-solution flag `+0x84` |
| `FUN_00460e30` | the constant-speed intercept, in the `u = 1/t` form ([`aim-assist.md`](../aim-assist.md)) |
| `FUN_00462ce0` | the accelerating intercept a motor round is led with, fed `ACCELERATION`, `VELOCITY` and the launcher's velocity |
| `FUN_004b7bf0` | a mount's muzzle position: the `gun` node's `firepoint`, or on an aeroplane the barrel that fires next |
| `FUN_004b7670` | the per-mount aim update: clamps to `gun_pitch`/`gun_yaw` and writes the aim quality `+0xa4` |
| `FUN_004b7e70` | pins a direction's `y` to a bound and rescales `x`/`z` to unit, the hull mount's elevation guards |
| `FUN_00460840` | the mount's slew step: snap at `dt × rate ≥ 1`, else interpolate by that fraction |
| `FUN_00538d70` | the interpolation itself: lerp inside `0.96`, slerp otherwise, swept half turn when opposed |
| `FUN_004b7590` | writes the mount's aim back onto its `gun` and `turret` nodes |
| `FUN_004761c0` | the recursive exact-name find from a vehicle root that locates `turret` and `gun` |
| `FUN_004d8e40` | the same search by name PREFIX under one node, used for a `guns` entry's mount |
| `FUN_004d1cc0` | reads a node's local position, the `firepoint` marker's, as the mount's muzzle offset |
| `FUN_00476250` | the spawn that copies the def's gun limits onto each mount |
| `FUN_004897c0` | the world tick over the vehicle list that drives the mount update |
| `FUN_004b2080` | weapon-slot lookup by numeric id |
| `FUN_004442a0` | clears a vehicle's weapon list |
| `FUN_004ba6f0` | the weapon-def flag parser: `CANNON` `0x40`, `DAMAGES_ZEPPELIN` `0x1000`, `REAR` `0x20000` |
| `FUN_004735b0` | loads `ai_skill_parameters`, including the `quick_draw_chance` pair at `DAT_0071c4b8` |
| `FUN_0047c210` | the roster spawn that interpolates the skills onto the vehicle |

## Open

- `FUN_00440ad0` also guards the shot routine's muzzle-position branch. The global it reads is
  identified (the `Network` config flag, above), but what that branch does differently under it is
  unread.
- Slot `+0x0c` is never written by either builder and never read. Padding or a dead field.
- Why the trigger routine considers only the first cannon in the list is unread. No shipped AI def
  carries two guns, so nothing distinguishes "deliberate" from "never exercised".
