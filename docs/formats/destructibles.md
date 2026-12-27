# World destructibles

Part of the [format documentation](README.md). How an `ANIMATION_DEFINITION` doubles as a
destructible world object, a hit-point pool, a damage-threshold script, and a death sequence
layered onto the ordinary animation container.

A destructible object is not a separate file type and has no format of its own. It is an
`ANIMATION_DEFINITION`, the container, sequences, events, node binding and both source forms
(zrdr readers vs the compiled `cam_anim`/`mis_anim` archives) are all documented in
[anim-definitions.md](anim-definitions.md), and everything there applies unchanged. This page
covers only the extra layer that makes one destructible: the `HEALTH` pool, the `ACTIVATION`
mode, the `DAMAGE_SEQUENCE` threshold script, the death sequence, and the collide set.

## Contents

- [Destructible pieces](#destructible-pieces)
- [Activation](#activation)
- [Health thresholds](#health-thresholds)
- [Damage and death sequences](#damage-and-death-sequences)
- [Starting destroyed](#starting-destroyed)
- [Definition binding](#definition-binding)
- [Which node takes the hit](#which-node-takes-the-hit)
- [Water-tower example](#water-tower-example)
- [Generated models](#generated-models)
## Destructible pieces

A destructible is any animation definition whose header carries these:

| Field | Reader key | Compiled key | Meaning |
|---|---|---|---|
| Hit points | `HEALTH [n]` | `health` (float) | The object's HP pool. **Any def with `health > 0` is destructible**, this is the whole test. |
| Damage mode | `ACTIVATION` (usually absent) | `activation` | The plane's fate on contact: `WeaponHit` (solid, graze/crash) or `WeaponOrCollideHit` (breaks, plane flies through). Both take collision damage. |
| Damage script | `DAMAGE_SEQUENCE [ … ]` | a sequence named `DAMAGE_SEQUENCE` | A threshold script of `IF ANIM_HEALTH n` branches escalating visible damage as HP falls. |

Everything else is ordinary sequences and events. When the object dies, a normal named
sequence (the **death sequence**) runs the healthy→destroyed swap, debris, fireballs and smoke.

Across the compiled archives of this install, **2,603 defs carry `health > 0`**; of those,
**2,565 are `WeaponHit`** and **44 are `WeaponOrCollideHit`**. The `ANIM_HEALTH` conditions live
exclusively inside `DAMAGE_SEQUENCE` (4,131 of them, none anywhere else).

## Activation

The reader source usually omits `ACTIVATION` on a destructible entirely (the water-tower def
below has no `ACTIVATION` key); the compiler assigns the default `WeaponHit`. The compiled form
always states it explicitly. The two values:

- **`WeaponHit`**, the object is **solid**: a plane flying into it grazes or crashes. This is
  the overwhelming majority (2,565 defs): buildings, tanks, towers, refinery structures, AA guns.
- **`WeaponOrCollideHit`**, the object **breaks and the plane flies through unharmed**. Exactly
  **44 defs** in the whole install, and they are a deliberate, hand-picked set (below).

> ⚠ **The enum gates the PLANE's fate, not the object's.** Every destructible takes severity-scaled
> collision damage, whichever value it carries: ramming a `WeaponHit` building plays both the plane
> crash and the building's destruction, and a survivable graze advances its `DAMAGE_SEQUENCE` stages
> while the plane flies on. Reading it as "what can damage it" (`WeaponHit` = weapon fire only,
> ramming leaves the object intact) is the mistake to avoid; the census below does not support it.
> The crash explosion has no blast radius, so the damage is contact-borne: crashing beside a
> destructible damages it not at all.
>
> `activation` is the animation record's `+0xa1` byte. The animation-definition loader
> `FUN_005230d0` registers a damage handler per record keyed on it (0 registers slot 0 only, 1 slot 1
> only, 2 both), and the slot-0 handler `0x004e7220` re-checks the byte itself, accepting
> `+0xa1 ∈ {0, 2}` and refusing everything else (`0x004e7234`). A collision is delivered through slot
> 0 as an ordinary `wep_24` weapon hit, so `WeaponHit` (0) and `WeaponOrCollideHit` (2) both take it.
> The handler subtracts the object's own damage reduction (`+0xbc`) from the incoming health damage,
> applies the remainder to the pool at `+0xb8`, and re-runs the `DAMAGE_SEQUENCE` evaluation, which
> is where the severity scaling shows. See [`../org/flightModel.md`](../org/flightModel.md)'s
> "Collision damage" for the severity law and the handler's arithmetic.

`proximity_damage` is a **separate** header flag and is `false` on every case examined here,
including both collide members and plain `WeaponHit` destructibles, it does *not* encode the
collide mode. The collide behaviour is carried entirely by the `activation` enum.

### The 44 collide-destructibles

| Chapter | Objects | Health | What |
|---|---|---|---|
| C2 | `fcpan01`–`fcpan39` | 0.01 | Hollywood facade panels, fly-through set dressing (39 defs) |
| C5 | `w_win01`–`w_win04` | 0.01 | Warehouse windows (anim names `smash_me1`–`smash_me4`) |
| C5 | `agyrobus` | 70.0 | The autogyro bus, the only substantial collide-destructible |

39 + 4 + 1 = 44. All but the autogyro have `health 0.01`, i.e. they shatter on the lightest
touch: they exist to break when you fly through them, not to be a combat target. Everything
outside this set is solid on contact, but still takes collision damage (see the ⚠ above).

## Health thresholds

A `DAMAGE_SEQUENCE` is a single sequence whose body is an `IF`/`ELSEIF`/`ELSE`/`ENDIF` chain
(the condition and control-flow events themselves are documented in
[anim-definitions.md](anim-definitions.md)). Its condition is `ANIM_HEALTH n` (compiled:
`AnimHealth`), and:

> **`ANIM_HEALTH n` means `health <= n`**, "worn down to n or below", **not** "equal to n" and
> **not** a fraction. The value is an absolute HP number in the same units as the def's `HEALTH`.

Because the test is `health <= n`, the script **must list the lowest threshold first**: an
`IF health <= 18` has to precede `ELSEIF health <= 36`, or the `<= 36` branch would swallow every
value that also satisfies `<= 18` and the more-damaged effect would never be reached. So the
authored order runs *most-damaged branch first*, which reads backwards from the object's
timeline but is exactly right for a falling-through `<=` cascade.

**The fractions are a reading aid, not the encoding.** Damage stages are conventionally placed
at round fractions of a def's own `HEALTH`, the recurring thresholds are 0.85, 0.75, 0.60, 0.50,
0.30 and 0.25, but each is written out as the absolute product (`0.60 × 60 = 36`). Two
progressions dominate:

- **Two-stage `{0.60, 0.30}`**, smoke then fire. The standard escalation calls
  `sputter_black_smoke_obj` at the 0.60 stage and `sputter_fire_smoke_obj` at the 0.30 stage
  (48 defs use each).
- **Three-stage `{0.85, 0.50, 0.25}`**.

## Damage and death sequences

The two are different sequences with different jobs:

- **`DAMAGE_SEQUENCE`** is *progressive* damage, the smoke/fire escalation while the object is
  still standing. It is re-evaluated as HP drops.
- The **death sequence** is what runs once when HP reaches zero. It is an ordinary named
  sequence (the water tower's is `destroy_h2twr`), and its first job is the healthy→destroyed
  node swap (`OBJECT_ACTIVE_STATE healthy INACTIVE` + `destroyed ACTIVE`), followed by debris
  and effect calls.

The extraction's `unknown_seq`, the array's last sequence (below), carries **2,360 `CallAnimation`
events to 30 names**. The live world-effects runtime handles 2,196 of them through eight names
once its transitive call closure is counted: `large_30sec_fire` (1,035),
`great_balls_of_fire` (432), `large_fireball` (307), `large_black_smokeball` (288),
`biggun_flying_parts` (84), `dblcannon_flying_parts` (46), `big_splash` (3), and
`big_ripple` (1). The other 164 calls target 22 live-object choreography definitions,
zeppelin/aircraft/vehicle motion, node swaps, or wrappers into that handled set, and must
remain on the world runtime rather than be relocated as effect templates. The exhaustive
classification and per-target shapes are in the retired `analysis/death-effect-closure/`
(`git show analysis-archive:analysis/death-effect-closure/FINDINGS.md`).

**`unknown_seq` is an extraction artefact, not a record of its own.** The compiled archive stores
a destructible's `DAMAGE_SEQUENCE` record (`anim+0xd4`) before its sequence array, and the
extraction reads the array first, so its `sequences[0]` is the damage record and its
`unknown_seq` is the array's last sequence (decode and census:
[`../org/sequences.md`](../org/sequences.md), "The index is the authored ordinal"). It is non-null
on 1,544 defs, all of them `health > 0` and `WeaponHit`. Which sequence is last varies: for the
water tower it is the second puffer sequence (`h2twr_puffer2`, ON_CALL, which `destroy_h2twr`
calls), and for CM18's `cg1zmaingun5` it is the whole death, `destroy_maingun`.

**The death runs the array, and the array includes that last sequence.** `AnimDefinition.Parse`
restores the loader's order, so the death's `Start` runs the last sequence when it is Initial (1,409
defs) and a `CALL_SEQUENCE` reaches it when it is ON_CALL (135). This is where ~all of
`large_30sec_fire`'s 1,035 death calls live; dropped, the game's most-called death fire never plays
from a compiled death site at all. The `DAMAGE_SEQUENCE` record is not part of the start: the
original steps it from the damage handler once per hit, the lethal one included, and never from a
kill by `CALL_ANIMATION`.

## Starting destroyed

An object can read destroyed from the first frame without ever taking a hit: a start-state
script or an `ON_STARTUP` sequence can author the same healthy→destroyed
`OBJECT_ACTIVE_STATE` swap the death sequence runs, outside `DamageAt`. The engine's
`DestructibleDamage.SyncDestructiblePool` mirrors that swap into the object's `DestructibleRegistry`
pool (`Health` to 0, `Status` to `Destroyed`) whenever the dispatched event's role name matches
the healthy/destroyed/`dbase` convention, so a later hit finds the pool already dead instead of
replaying the whole death choreography on an object that already looks wrecked. Bootstrap
registers each anchored destructible before dispatching its own `RESET_STATE`, so a def
authored to start destroyed in its `RESET_STATE` reaches the same sync; no shipped def in this
install uses that shape, so it is verified structurally rather than against authored data.
Regression: the `start-state-swap-pool` suite (`CSVM/src/Testing/DestroyChoreographySuites.cs`).

⚠ `dbase` ON is only half a death, and never a death in a `RESET_STATE`, which states what
stands rather than what has fallen. A sweep of every def in all eight chapters' mission programs
finds `dbase` switched ON in a `RESET_STATE` for three defs only: the two 8-inch cannons
(`8igun01` in C3, `8igun99` in C4, the mansion gun), where the node is the concrete plinth a live
gun stands on beside `healthy` ACTIVE, and C3's `susp_bridge`, whose baseline names no
healthy-role node at all. Every other `dbase` activation in the install is in a sequence, across
128 sequences. Three of those families carry no other destroyed-role switch in
the block (`litemast*`, `sboxes*`, `tugandbarge0*`), so the `dbase` rule cannot be dropped, only
kept out of the baseline. The one sequence-side activation that is not a death is the Barracuda's
`sub_movement`, which raises `dbase` with the hull as the submarine surfaces; it carries no
`HEALTH` and drives no pool, so the rule never reaches it. Regression: the `chapter-census`
suite asserts both cannons boot standing, and `called-death-chain` asserts the bridge does.

⚠ The same swap read backwards is a revival, and a def's own death choreography is never one. A
wreck that clears itself away switches its own destroyed-role nodes back off as a late step of
dying, and `dbase` is a destroyed-role name here, so taking those events for a repair hands a
killed pool full HP back after the visible death has played. The death chain that reading covers
is `DestructibleDamage.OwnDeathSequencesOf`: the def's non-ON_CALL sequences and the ON_CALL
sequences those reach through `CALL_SEQUENCE`. A sweep of the 2,603 defs
carrying `HEALTH` across all eight chapters' mission programs (a def with no pool has nothing to
revive, which leaves the aircraft crash defs out of scope) finds fifteen whose death chain authors
a revival-shaped `OBJECT_ACTIVE_STATE`, all of them a wreck removing itself: the Barracuda
(`sub_destruction`, in both C3/M03 and C3/IA1) switches `dbase` off in the same block that hides
`subhealthy` and shows `subdestroyed`, then sinks `subdestroyed` away 115 s later; C2/M01's four
barges (`tugandbarge01` to `04`) drop `dbase1` some ten seconds into `barge_destroy0n`, once the
hull has settled; C1/M05's nine lifesavers (`lifesaver11` to `lifesaver33`) switch `healthy` and
`destroyed` both off in one breath; and C5's `agyrobus` authors its switch in a called sequence,
`destroy_craft` ending on a `CALL_SEQUENCE` into the ON_CALL `randomdestseq`, one of whose two
even-odds branches drops `destroyed` as the wreck tumbles under gravity. That last one is the only
def of the fifteen whose switch sits in a called sequence rather than in its own non-ON_CALL
sequences. No def in the install authors a genuine
repair there, so a revival can only arrive from a `RESET_STATE`, another def's script, or an
ON_CALL sequence the def's own death chain never calls. Regression: the `death-not-a-revival`
suite.

The cross-mission state log is the other way an object starts destroyed. The original opens a
later mission of the chapter on the carried state itself, a destroyed pose (the `PERSIST_LOG`
reader defs such as `ucamp_dest` and `tower_dest` are the silent destroyed variants), never on a
replayed death; see [saved-games.md](saved-games.md). The engine's `CampaignPersistLog.ApplyTo`
therefore goes through `AnimRuntime.CarryState`, not `DamageAt`: the pool is written directly
(`Health` 0 and `Destroyed`, or the carried HP at its `DAMAGE_SEQUENCE` stage) and the nodes take
the pose the death ends in, read off the death's own sequences as the healthy-off and
destroyed/`dbase`-on switches. No fireball, debris, sound or stage puffer plays, and a later hit
on the object finds the pool dead and is a no-op. ⚠ That read follows `CALL_SEQUENCE` into the
def's own `ON_CALL` sequences, because nothing replays a call when the pose arrives without
choreography: C3's `susp_bridge` switches two of its spans off in `part1_fire_puffer` and
`part5_fire_puffer`, and a pose stopping at the main sequences drops the ropes and leaves those
two hanging in the air. Regression: the `carried-state-silent`, `carried-pose-called-sequence`
and `campaign-persistence` suites.

## Definition binding

A destructible def anchors to scene nodes exactly like any animation definition (full rules in
[anim-definitions.md](anim-definitions.md)), and two of those rules do the work:

- **`NAME` is a wildcard, so one authored def serves many instances.** The water tower's
  `NAME` is `ap_h2otwr*`; in C1 that one reader definition compiles into four independent
  instances (`ap_h2otwr1`, `ap_h2otwr2`, `ap_h2otwr4`, `ap_h2otwr5`), each with its own HP.
  - ⚠ **The compiler does NOT always give the expanded instances distinct names, so `NAME` alone
    cannot identify one.** C1's two airfield hangars are both `NAME air_gen` with
    `ANIMATION_ROOT_NAME healthy`; the only thing separating them is the symbol table, where
    `air_gen` names `eairg32`'s nodes and `air_gen#1` names `eairg31`'s. The same holds at scale
    for zeppelins: every mission's turret/engine defs are `ctur1`…`leng42` on every airship, and
    a chapter's gamez carries up to nine of them. **Bind a compiled def through its symbol table,
    never its `NAME`**, matching by name gives each twin all the anchors and they cross-bind.
- **`ANIMATION_ROOT_NAME` names the node the anim attaches to inside each instance**, and the
  destructible convention is a paired `healthy`/`destroyed` node group. The tower roots on
  `h2twr_healthy` and its death sequence toggles `h2twr_healthy`↔`h2twr_destroyed`. This
  `_healthy`/`_destroyed` (also bare `healthy`/`destroyed`, and object-specific spellings) pairing
  is pervasive: C1's gamez alone carries hundreds of such nodes.

## Which node takes the hit

A destructible's HP pool does not sit on its `NAME` anchor. The animation-definition loader
`FUN_005230d0` walks every record and, for `activation` 0 or 2, calls
`FUN_005abbf0(record, *(record + 0x6c), …, 0x004e7220)`. The slot-0 weapon-hit handler is therefore
registered on **`def+0x6c`, the animation-root node**, which is `ANIMATION_ROOT_NAME` resolved
inside the definition's own subtree, falling back to `def+0x48` (the `NAME` anchor) when the root
name is absent or resolves to nothing ([../org/sequences.md](../org/sequences.md), "The two roots are
different fields"). `FUN_005abb20` hangs the handler off a list on the node itself (`node+0xbc`), so
several definitions can register on one object without displacing each other, each on its own node.
Registration does not stop at that one node. `FUN_005abaa0` passes the animation root to
`FUN_005abad0`, which recurses over the root's subtree and writes the new handler into `+0xbc` on
every descendant still carrying the value the root itself held, so a descendant a deeper definition
already registered keeps its own handler and shields everything under it.
The impact dispatcher `FUN_005abcf0` reads that list off the **struck** node alone: it takes the
hit record's node (`hit+0x24`, written by `FUN_004c7f50` for whichever node's model the ray met) and
returns 0 when `node+0xbc` is null. The dispatcher never walks a parent chain, the load-time stamp
did that work already, so a hit is answered by the nearest registering ancestor-or-self of the
struck node, the registering node is always an animation root, and a round on a piece outside every
animation root's subtree does nothing at all to the group around it.

> **A hit belongs to the definition whose animation root covers the piece that was struck**, not to
> the definition that happens to name the group. Two destructible defs anchored on one node are told
> apart by nothing else.

The root is not always the piece a shooter would aim at. C3's Barracuda authors `sub_destruction`
`HEALTH 200` with `ANIMATION_ROOT_NAME subgen_doors`, the hangar-door block at the inboard end of the
flight deck under the conning tower. That node is a sibling of the hull meshes (`sub_body`,
`sub_body2`, `sub_tower`, `sub_runway`, `sub_doors`) under `subhealthy`, not their parent, and no
other def with `health > 0` anchors under `subhealthy` at all, so only a round that strikes the
hangar mouth itself reaches the submarine's pool.

That matters wherever one object authors two independent deaths. Across the whole install, 10 of the
2,603 destructible defs' `NAME` groups carry defs with **different** animation roots:

| Where | `NAME` | The two pools |
|---|---|---|
| `C1/M05/mis_anim` | `lifesaver11`–`lifesaver33` (9 sites) | `lifefallNM` `HEALTH 60` rooting on `lifeballoon`, the balloon's own burst-and-fall; `lboat_destructionNM` `HEALTH 40` rooting on the `lifesaverNM` group, the lifeboat's explosion |
| `C2/cam_anim` | `sghangar` | `tbridg1_fire` `HEALTH 15` on `tarzan_bridg1`; `tbridg2_fire` `HEALTH 5` on `tarzan_bridg2` |

CM10's attack balloons are the worked case. Shooting the envelope has to reach `lifefallNM`, whose
eight `OBJECT_MOTION` events drop the `lifeboat` under `GRAVITY -10`, drop `lifeballoon` under
`GRAVITY -5` and fling `b_part1`–`b_part6` at 10–16 m/s, alongside seven `OBJECT_OPACITY_FROM_TO`
fades and fourteen puffer states. Reaching `lboat_destructionNM` instead leaves the envelope with
nothing but the RESET-derived healthy→destroyed swap, so the destroyed balloon hangs where it died.

The addresses behind each step, for a reader re-checking the rule:

| Step | Where | What it does |
|---|---|---|
| Registration | `FUN_005230d0`, `0x00523280`-`0x005232ee` | Branches on `def+0xa1`: 0 calls `FUN_005abbf0(def, def+0x6c, (def+0x9c >> 22) & 1, 0x004e7220)`, 1 calls `FUN_005abc30(def, def+0x6c, 0x004e7150)`, 2 calls both. The node argument is always `def+0x6c` |
| Attach | `FUN_005abb20` | A node whose `+0xbc` is null, or holds a list it does not own (`FUN_005aba60`), gets a new list copied from the inherited one, then `FUN_005abaa0` writes the slot |
| Stamp | `FUN_005abad0`, `0x005abada`-`0x005abb13` | Recurses over the node's children (`+0x56` count, `+0x5c` array) and writes the new list into `+0xbc` wherever it still equals the old one. It never touches a parent or a sibling |
| Hit record | `FUN_004c9a00`, `0x004c9bd6` | After `FUN_0055c9c0`'s polygon test succeeds, records the node it was called on, the node whose model the ray met, through `FUN_004c7f50` into `hit+0x24` |
| Dispatch | `FUN_005abcf0`, `0x005abd1c`-`0x005abd2f` | Reads `hit+0x24`, then that node's `+0xbc`, and returns through `0x005abf6c` when either is null; otherwise calls slot 0 at `0x005abe68` |

C3's suspension bridge shows the stamp's reach. `susp_bridge` (`HEALTH 7`) roots on `rope1`, a
leaf; the deck (`part1`-`part5`, `part3a`-`part3c`), `rope2` and `dbase` are its siblings under the
`susp_bridge` group, and no def roots on any of them, so only `rope1`'s model answers for the pool.
The siblings still stop a round. `FUN_004c9a00` enters a node only past five gates: `ACTIVE`
(`0x004c9a09`), `INTERSECT_SURFACE` (`0x004c9a17`), the weapon's exclusion mask (`0x004c9a24`, which
excludes nothing shipped, [../org/weaponRay.md](../org/weaponRay.md)), the zone gate
`FUN_0056c430(node+0x30)` on the node's `zone_id` (`0x004c9a54`, [gamez.md](gamez.md)), and, while
`DAT_0071e8ac` is set, `node+0xc4` against `DAT_009be6f8` (`0x004c9a72`). One more check sits
before the polygon test itself: the model pointer `node+0x3c` must be non-null (`0x004c9ba2`), and
`node+0xc4` must be greater than `DAT_0071e8b0` (`0x004c9ba9`-`0x004c9bb5`), or the node's own model
is never tested. `dbase` carries both flags and a model, and the def's `RESET_STATE` holds it
`ACTIVE` while the bridge stands. `dbase` and `rope1` share `zone_id` 1, so they pass or fail the
zone gate together. What `+0xc4`, `DAT_009be6f8` and `DAT_0071e8b0` hold is not decoded, so that
`dbase` passes either `+0xc4` check is not shown; `rope1` faces the same two comparisons. The
bridge's death normally arrives through `bridge_truck01`'s chain reaction, which `CALL_ANIMATION`s
`rope1burn`.

The `g_tower*` guard towers root on `healthy`, the standing model itself. In C3/M01 no round
reaches them: `support\c3\m01.gw` opens with
`WorldPartitionSetActive off -15360 -7168 -8192 -14336`, a rectangle over all seven towers that
clears `ACTIVE` on the `g28515` and `town_2` groups above them
([interp.md](interp.md#worldpartitionsetactive-nodesetactive-selected-by-area)), and `FUN_004c9a00`
returns at its `ACTIVE` gate before it reaches their children. `support\c3\m02.gw` switches the
same rectangle back on.

## Water-tower example

`extracted/C1/zrdr/ap_h2otwr.zrd.json` is one reader definition, `NAME ap_h2otwr*`,
`HEALTH 60`, no `ACTIVATION` key (the compiler assigns `WeaponHit`). Its structure, with the
real values:

**`RESET_STATE`** (base state at load), `h2twr_healthy` ACTIVE, `h2twr_destroyed` INACTIVE.

**`DAMAGE_SEQUENCE`**, the progressive-damage script:

```
IF     ANIM_HEALTH 18 -> CALL_ANIMATION sputter_fire_smoke_obj  WITH_NODE h2twr_healthy
ELSEIF ANIM_HEALTH 36 -> CALL_ANIMATION sputter_black_smoke_obj WITH_NODE h2twr_healthy
ELSE ENDIF
```

With `HEALTH 60`, the thresholds are 36 (= 0.60) and 18 (= 0.30), the `{0.60, 0.30}` smoke-then-
fire progression: black smoke once worn to `≤ 36`, fire smoke once worn to `≤ 18`. Note the
lowest threshold is tested first, as the `<=` cascade requires. The compiled form delivers this
same block verbatim as a sequence literally named `DAMAGE_SEQUENCE`, with `AnimHealth 18.0` then
`36.0`.

**Death sequence** `destroy_h2twr`, `h2twr_healthy` INACTIVE, `h2twr_destroyed` ACTIVE (the swap).

**Ballistic debris**, two unnamed sequences fling the mid and upper tower sections as rigid
bodies via `OBJECT_MOTION` (the ballistic form; channels documented in
[anim-definitions.md](anim-definitions.md)). For `h2twr_middle`: `START_TIME` +2.2 s,
`GRAVITY LOCAL -2`, `TRANSLATION_RANGE_MIN [10, 30, 2.5, 0]` / `TRANSLATION_RANGE_MAX
[10, 70, 4.5, 0]`, `FORWARD_ROTATION [TIME 60, 0]`, `SCALE [-0.1, -0.1, -0.1]`, `RUN_TIME 5`, then
`OBJECT_ACTIVE_STATE h2twr_middle INACTIVE`. `h2twr_upper` is the same with `START_TIME` +2.0 s
and `FORWARD_ROTATION [TIME 70, 0]`. (The negative `SCALE` is the section shrinking to nothing as
it tumbles clear. `TIME 60` is 60°/s, a rate, not a total angle, turned about the horizontal
perpendicular of that draw's own 30–70° launch, so the section turns at 0.22–0.7 rad/s.)

**Puffers**, two `ON_CALL` sequences (`h2twr_puffer`, `h2twr_puffer2`), each a `PUFFER_STATE`
loop of 13 iterations on the `splashbase` texture (`PUFFER_STATE` schema in
[effects.md](effects.md)), invoked from the death sequences via `CALL_SEQUENCE`.

## Remake node resolution (`DestructibleRegistry`)

`Resolve` puts the rule above into the scene tree: a pool answers for its **damage node** (the
animation root) and everything under it, and for nothing else. A raycast hit lands on a collider two
levels below the mesh node it was carved from, so resolving one climbs the parent chain from the
struck collider and takes the first claim it meets, which is the remake's reading of the load-time
stamp, the nearest registering ancestor-or-self.

Each pool claims two nodes on the way in: its damage node outright, and its **anchor** only as a
fallback. An anchor claim is an addressing convenience rather than a registration, since the
original registers nothing on `def+0x48`, so a climb that arrives at a live pool through its anchor
alone answers with nothing and goes no further up. Ending the climb there rather than passing it on
is what keeps a round off pools the original carries no handler for: the zeppelin zone pools below
are remake modelling, and the next claim above a cannon or an engine nacelle is the airship's
gasbag. C2B/M04's Gemini is the worked case. The deploy definition's `RESET_STATE` holds `gunback`
and `gun1` inactive and `upper_br_door` shut, so the hatch is the only solid geometry over a stowed
broadside cannon; a round on it answers nothing instead of draining the cannon's HP through
`lbroad11`. The cannon's `turret` and `gun1` sit *inside* `gunback`, the def's own animation root,
so they belong to the cannon whenever they carry a collider at all, which is once it deploys.

Three things qualify the anchor rule:

- **A strike on the anchor node itself still answers.** The probes, the objective marker layer and
  the AI target pool address a destructible by its anchor; only a climb that crossed at least one
  parent is a hit on geometry the pool does not stand for.
- **A destroyed pool is exempt**, and its anchor claim answers through the climb again. Its own
  death hid the node the pool stands for, and a round into the wreck still belongs to it. C3/M03's
  Barracuda is the case: `sub_destruction` `HEALTH 200` anchors on the whole `barracuda` group but
  roots on `subgen_doors`, so the hull meshes under `subhealthy` cost the submarine nothing and the
  hangar mouth alone takes fire, and the whole group answers once the boat is dead. That also
  decides what a blast spends, since `Projectile.ApplyDamage` gives one splash share per world
  object: a `wep_07` FLAK burst over the boat has one recipient on it rather than six, and the
  pool's 200 HP takes the authored six hits.
- **Compiled beats reader.** A compiled def and a reader wildcard can anchor to *different* nodes of
  one object: the water tower's compiled def roots on `ap_h2otwr1` while its reader def's `*` also
  grabs the inner `ap_h2otwr.flt`. The nearest compiled claim up the chain wins, and failing any
  compiled claim the nearest reader one, since the compiled def's `DAMAGE_SEQUENCE` and death
  sequence are the real ones. `Instance.Anchor` stays the animation anchor either way, so
  `ANIM_HEALTH` evaluation and the marker layer do not care which node a hit resolved through.

Resolving every collider of the eight chapter worlds plus C2B/M04 and C3/M03 through this rule, 814
of the 6,146 colliders a ray can actually meet answer a pool, against 1,038 when an anchor claim is
allowed to catch a climb. The 224 that stop answering are geometry no animation root covers: wreck
parts under a `destroy` group, `shadow` and `dbase` planes, the lighthouse base beside
`litehshealthy`, the strut group beside a zeppelin engine's `healthy`, and the rest of the
suspension bridge beside `rope1`, the seven-HP rope the whole span hangs on. Eight pools stop
answering outright, and each is a second registration of one def on an outer wrapper node
(`mineshack` inside `mineshack.flt`, `grasshut1`..`grasshut3` around a `grasshut`) whose twin pool
own-claims the same damage node and still answers for the object. One pool starts answering, the
water tower's reader def, whose model-less `h2twr_healthy` carries the whole tower below it.

Two limits of the modelling:

- A def with `HEALTH 0` and `ACTIVATION WeaponHit` stamps its subtree in the original but registers
  no pool here, so its nodes resolve to whatever claims them higher up rather than to a pool with no
  HP to lose. Every `gasbag*` def has that shape.
- A zeppelin's zone HP comes from its `zeppelins.json` record rather than an animation definition,
  and `ZeppelinRuntime.WireDamage` gives those zones registry pools so that one hit path serves
  both. Those pools claim nodes the original registers nothing on, which is the reason an anchor
  claim must not answer through a climb.

Two death-sequence shapes the registry's per-instance state has to track beyond the swap above:

- **A chained death**, where the healthy→destroyed swap is authored in a `CALL_ANIMATION` target
  rather than the def's own sequences (C1's `gate2` chains to `blockit2`). The registry remembers
  the chained def so a reset can stop it too and restore whatever it moved.
- **A death that dispatches `CALL_ANIMATION` onto its own anchor**, not a chained def, C2's facade
  panels each call the shared `facade_parts` template. The registry records the actual anchor the
  call used (a pooled library root uses its own copy, not the call site) so a reset can find and
  stop it.

## Generated models

Our generated models (`data/generated_models`) are no chapter object, so no shipped definition binds
them. `GeneratedModels.Wire` registers a definition built in code on each placed root with
`Destructibles.Register`, after the bootstrap, as `ZeppelinRuntime` registers a zone it has no def
for. A set piece's landmark (the viaduct, tunnel and dam pieces, `GeneratedModels.Stands`) has no hit points and takes none. The definition is a reader-shaped `AnimDefinition` parsed from the compiled schema above, with
`LOCAL_NODES_ONLY` so every name resolves inside its own model:

- `RESET_STATE`: `pm_healthy` ACTIVE, `pm_destroyed` INACTIVE.
- `DAMAGE_SEQUENCE` (Initial), the standard two-stage `{0.60, 0.30}` progression:
  `IF ANIM_HEALTH 0.3·HP → CALL_ANIMATION <fire> WITH pm_healthy`,
  `ELSEIF ANIM_HEALTH 0.6·HP → <smoke>`, `ELSE`, `ENDIF`.
- A death sequence (Initial): `pm_healthy` INACTIVE, `pm_destroyed` ACTIVE, then each chapter death effect
  `AT_NODE pm_site` 0.4 of the model's height up, 0.1 s apart, and its set's `SOUND`s at the same
  point (below). `pm_site` is an empty node never hidden, the part a chapter wreck's `dbase` plays.

The effect names are each model's one `ModelEffects` record: `sputter_black_smoke_obj` and
`sputter_fire_smoke_obj` for the stages; for a building the mineshack's burst (`large_fireball`,
`great_balls_of_fire`, `large_black_smokeball`), for a tent, crate or flak battery `small_fireball` and
`large_black_smokeball`. Every one is a world-effects name (`EffectCatalogue.EffectAnimNames`) and
ships in every chapter's `cam_anim`, so a model's effects resolve whichever chapter a biome borrows.

A set may instead name effects of our own (`GeneratedEffects`, the `genfx_` names). Every destructible
model with a baked atlas does, by class; its damage stages stay the chapter pair, and the models of
tiling materials (`farm_town.py`'s) keep the chapter sets.

| Class | Death | Models |
|---|---|---|
| House | `genfx_house_blast`, `genfx_house_fire`, `genfx_house_smoke` | houses, the store, church, depot, signal box, vent house, barn, camp buildings, plane shelter, control tower |
| Works | `genfx_large_blast`, `genfx_large_fire`, `genfx_large_smoke` | tipple, headframe, powerhouse, sawmill, hydro powerhouse, transformer yard, tipple ruin |
| Small | `genfx_small_blast`, `genfx_small_fire`, `genfx_small_smoke` | the cars of a train, sheds and small props |
| Engine | `genfx_house_blast`, `genfx_small_fire`, `genfx_house_smoke` | locomotive |
| Fuel | `genfx_oil_blast`, `genfx_oil_fire`, `genfx_oil_smoke`, then three `genfx_small_blast` | fuel dump, still |
| Timber | `genfx_timber_fire`, `genfx_timber_smoke`, no fireball | log deck, lumber stacks, tie stack, road trestle, fences |
| Mast | `genfx_small_fire`; the model tips over whole and lands in `genfx_collapse_dust` | pylon, radio mast, lookout, water tower, silo |

Each set also names the original sounds its death plays (`ModelEffects.Sounds`, `GeneratedModels.SoundsOf`),
taken whole from the chapter object closest to the class: its `SOUND` events' sound ids and their times
into the death. The death sequence plays them `AT_NODE pm_site` through the ordinary `SOUND` event, so
range and volume come from the sound's own definition. The `genfx_` effects draw sprites and carry no `SOUND`,
and none of the chapter effects a set calls (`large_fireball`, `small_fireball`, `great_balls_of_fire`,
`large_black_smokeball`) carries a `SOUND` either.

| Set | Sounds (s into the death) | Source |
|---|---|---|
| House | `ground_mixed_exp_sg` 0, `air_mixed_exp_sg` 0, `air_mixed_exp_sg` 3.5 (a thrown part's 3.5 s flight) | C1 `s_build`/`m_build`, a judgement: C5's warehouses `lwhouse` and `rwhouse` (`xplod_lwhouse`, `xplod_rwhouse`) author no `SOUND` of their own, and what sounds there is the windows and crates they set off |
| Works, and a building of the chapter set | `air_mixed_exp_sg` 0.6 | C4 `mineshack`, `shaft`, `sluice`, whose burst the chapter set plays |
| Small, Timber, Ammo, and a prop of the chapter set | `ground_mixed_exp_sg` 0 | `box_gen_destroy`, which C1's `crate*` and `trcargo*` and C1B's `freight*` call |
| Engine | `air_mixed_exp_sg` 0, 0.5, 1.0 | C4 `train01`'s `destroy_car01`, the train's engine |
| Fuel | `plane_destroy_sg` 0, `air_mixed_exp_sg` 0, `air_mixed_exp_sg` 3.5 | C1 `refuel1`..`refuel5` |
| Mast | `air_mixed_exp_sg` 0.6 | C1 `ap_radiotwr` |

Each pop of Fuel and Ammo adds the crate's `ground_mixed_exp_sg`, the sound of the small blast it draws,
at the middle of the pop's drawn time (0.6, 1.2 and 1.8 s), at the site. A pop's place and time are
drawn per model and the definition is shared by every model of its name, so the sound does not follow
its pop's draw. Timber takes the crate's sound because a chapter object of timber that burns without a
blast (C2/C3's `grasshut`) plays none, and every model that dies plays a sound. C1's water tower
(`ap_h2otwr*`) and every chapter AA gun (`aagun*`, `maagun*`) also die silent; the water tower and the
flak pit still sound as their classes (Mast, Ammo).

The sounds play once a model, never once a burst site, so a model's voices are its source's: three for a
house, as for a C1 building. The chapter path limits no voices, and a strike that kills a street of
houses fires three one-shots for each. The sounds are prewarmed with the session's
(`GeneratedModels.SoundNames`), since models are wired after the sound archive closes.

A blast is a flash, a hot core, lumps that grow out of it and embers that bounce. A fire is flames
on the wreck that die down, with sparks. A smoke is a first ball, a column that leans with height
and is lit warm at its base, then thin smoke. Each is a definition built in code over
`PUFFER_STATE` events that draw our own sprites (`data/generated_models/effects.py`), anchored on a
parentless root of its own name. `GeneratedModels.Builder` appends those roots to the gamez when it
places a model that names one, and `WorldEffectsFactory` adds the definitions to the program the
world-effects runtime binds (`GeneratedEffects.Extend`), so they are pooled and placed as a
chapter's are. A world that places no such model binds nothing of ours.

They differ from a chapter effect in six ways. A sprite fades in between 12 m and 40 m of view
depth (`near_soft`), where the original culls its explosions inside 70 m. The hit that kills
plays no damage stage, so no chapter fire puff hangs over the blast. An instance runs its own length
(`GeneratedEffects.SecondsOf`), not the runtime's 32 s, so an oil fire burns for a minute and a
half. The effects are called at the ground under the model, at two places along a model 24 m long
and three along one of 60 m, a quarter second apart. A blast takes the burst light and the heat
shimmer a weapon's fireball takes (`EffectCatalogue.BurstLightShapes`), which a chapter effect
called by a death does not. A fire's light on the ground is sized by `fire_light_size`, not by its
small sprites. A model placed as `<model>_borrowed` stands with the chapter set its own replaced,
for a side-by-side look.

Each effect's pool holds as many copies as `GeneratedEffects.SlotsOf` gives it. A death past the
pool takes the copy called longest ago, whose fire or smoke ends at once. A debris piece's landing
dust is skipped while its pool is full instead, since ending another piece's dust in mid air
shows and a missing puff does not.

A standing smoke (`genfx_stack_smoke`, `genfx_heap_smoke`) is one 8 s stretch of emission, called
again as it stops (`GeneratedModels.StepStanding`), so no instance outlives its pool copy. A
model's `smoke0` point (`GeneratedModels.SmokeOf`: the powerhouse's, the sawmill's and the vent
house's stack) smokes while the model stands, and `GeneratedModels.Stand` stands one at a world
point. Only the sources within 3.2 km of the camera are kept up, the nearest first, as many as
half the pool. A stack whose model dies emits for up to 8 s more.
Hit points follow the comparable chapter destructible's `HEALTH`:

| Model | HP | Source |
|---|---|---|
| crate | 5 | C1 `crate01`..`crate12` |
| crate_stack | 10 | two crates (TUNE) |
| flak_battery | 30 | C1 `aagun32`, C3 `aagun01`, C4 `aagun95` (`destroy_aagun*`'s `health`) |
| tent_wall, tent_bell | 15 | C2/C3 `grasshut` |
| windmill | 12 | C1 `ap_radiotwr`, a lattice tower |
| grain_bin | 20 | C4 `mineshack`, `shaft`, `sluice` |
| house, town houses, stores, barn, big_barn | 60 | C1 `s_build`/`m_build` |
| elevator_timber | 60 | C1 `ap_transmitter`, `ap_h2otwr` |
| elevator_concrete | 120 | twice the strongest chapter building (TUNE) |
| company_house, company_store, church, depot, control_tower | 60 | C1 `s_build`/`m_build` |
| water_tower | 60 | C1 `ap_h2otwr` |
| tipple | 120 | as elevator_concrete (TUNE) |
| headframe | 100 | (TUNE), steel |
| powerhouse | 80 | (TUNE); the stack falls with it |
| hopper_loaded, hopper_empty, boxcar, caboose | 20 | four times C1 `trcargo` (TUNE) |
| locomotive | 40 | (TUNE); a building's burst and a 20 m blast of 15, its boiler |
| farmhouse, sawmill, tipple_ruin | 60 | C1 `s_build`/`m_build` (TUNE) |
| bank_barn | 80 | (TUNE), stone storey |
| bunkhouse, cookhouse, plane_shelter | 40 | (TUNE) |
| silo, mine_portal | 30 | (TUNE) |
| springhouse, wagon_shed, camp_stable, log_loader, log_car, radio_mast, fuel_dump | 20 | (TUNE); the fuel dump a building's burst and a 25 m blast of 20 |
| corn_crib, chicken_house, log_deck, lumber_stacks, lookout, still | 15 | (TUNE); the still a 12 m blast of 10 |
| pump_trough, fence_split, fence_wire | 5 | as a crate (TUNE) |
| flak_pit | 30 | C1 `aagun**` (`turrets\aa_gun.zrd`); ammunition cooking off. Its gun site takes the chapter AA gunner, and the copy's names are indexed without the pool of the chapter definition its name matches |
| mg_nest | 30 | C5 M01 `maagun01` (`destroy_aagun01`'s `health`); ammunition cooking off. Its gun site takes the turret truck's gunner with a plane's .30 ([turrets.md](turrets.md#the-machine-gun-nest)) |
| flak_car, quad_car | 40 | a car's (TUNE); ammunition cooking off. The flak car's gun site `aagun` takes the chapter AA gunner, the quad car's `tcargun` the original's train gunner (`MSG_TUR_TRAIN`, the 60-calibre slug gun held at 20 to 80 degrees of elevation; its 2.5 s refire is one barrel's, so the career's train fires every 0.625 s) |
| transit_shed | 80 | (TUNE) |
| harbour_crane, oil_tank | 60 | the tank C4's helium dock tanks (TUNE), a 35 m blast of 40 |
| freighter | 150 | twice C1B's freighter hold (TUNE) |
| fort_wall, fort_barracks | 60 | C1 `s_build`/`m_build` (TUNE) |
| fort_gate, fort_tower | 80 | (TUNE); the tower's gun site is the mg_nest's |
| fort_magazine | 100 | (TUNE); ammunition cooking off and a 50 m blast of 40 |
| mission_church, burnt_elevator, iron_furnace | 150 | (TUNE); every ruin falls in dust and nothing in one burns, so its second damage stage smokes as its first does |
| iron_stack, iron_hall | 120 | (TUNE) |
| temple_gate | 100 | (TUNE) |
| burnt_bank, iron_stoves | 80 | (TUNE) |
| mission_arcade, temple_shrine, burnt_store, iron_chimney, iron_ovens, iron_engine | 60 | (TUNE) |
| mission_cells, burnt_crib | 40 | (TUNE) |
| temple_wall, temple_idol, burnt_church | 30 | (TUNE) |
| mission_wall, mission_well, burnt_house, burnt_tank | 20 | (TUNE) |
| mission_cross | 10 | (TUNE) |
| dump_stack, dump_tarp, dump_drums | 10, 15, 15 | the crate_stack, tent_wall and tent_bell they stand in for; the stack a 20 m blast of 12 |

Two things no chapter definition authors are done in code on the definition's death
(`AnimRuntime.DestructibleDamaged`): the wreck's `debris` pieces are thrown from 0.6 of the
model's height to where they lie, on an arc and a spin drawn from the world seed and the model's
index. A model whose set names a landing effect (`ModelEffects.Landing`, `genfx_debris_dust`)
throws them with weight instead (`GeneratedModels.Arc`): each piece starts
inside the body on the side it will lie, flies under gravity, lands short of its rest pose where
it calls the landing effect, bounces once and settles; a longer piece rises less and turns less.
A mast or a tower tips over whole first (`ModelEffects.Topple`): its standing meshes turn about the
model's foot toward where the wreck lies, ever faster and a taller model more slowly, and the wreck
shows when it is down. The fall is a picture alone: the hulls swap at the death as any model's do.
The pieces are the wreck's own nodes, so they stay where they rest. Both throws are functions of
the seed, the index and the piece, stepped on the session clock. A crate, crate stack, grain bin, locomotive, still or fuel dump passes blast damage to every other generated model
within its radius 0.3 s later (full inside half the radius, none at its edge), so a stack sets off
the crates beside it. The blast spends through `DamageAt`, which credits the shooter of the first
kill and does nothing on a machine that replicates damage.

## Evidence & limits

This page states current format facts. Claim-specific evidence and limits remain beside the claims they support.
