# Sound readers and WAV format

Part of the [format documentation](README.md). This page covers shared sound definitions, player
volume and pitch curves, the sound archives, and the WAV container. The readers are `SoundDefs.cs`,
`SoundZbd.cs`, `WavFile.cs`, and `FlightAudio.cs`.

## Contents

- [Sound sets](#sound-sets)
- [Sound groups](#sound-groups)
- [The music channel](#the-music-channel)
- [Player curves](#player-curves)
- [Enhanced Sound](#enhanced-sound)
- [Hits on a zeppelin](#hits-on-a-zeppelin)
- [Sound packs](#sound-packs)
- [Subtitles](#subtitles)
- [The sound archives](#the-sound-archives)
- [WAV format](#wav-format)
## Sound sets

`SETS` alternates set-name → list of entries. Entry shape:

```
[snd_name, wavName, FLAG…, KEY, [values], …]
```

- **Bare flags:** `LOOPED` (plays as a forward loop), `3D` (positional), `FREQUENCY`
  (the buffer gets the frequency control, without which every pitch write on it is refused, see
  [below](#a-definition-is-pitched-only-when-it-carries-frequency)), `SFX`, `PURGEABLE`,
  `OPTIONAL`.
- **Valued keys:** `RANGE [fullVolumeDist, audibleDist]` (meters), `VOLUME [gain]`,
  `QUEUE [waitSeconds]`, `QPRIORITY [n]`.

### Which channel a definition plays on

⚠ **`3D` is the positional opt-in, not the default.** Only 124 of the 2,766 shipped definitions
carry it, every one of them also carries `RANGE`, and no definition carries `RANGE` without it. A
definition with neither is not a positional sound with default distances; it has no distance model
at all. The flags sort the whole library into four channels, and the classes do not overlap:

| Class | Marker | Count | Where it plays |
|---|---|---|---|
| Positional | `3D` (+ `RANGE`, `SFX`) | 124 | a point in the world, `WorldSounds` |
| Radio line | `QUEUE [seconds]` | 2,538 | the mission radio queue, no position |
| Music | `MUSIC`, or a `mu`-prefixed WAV or group | 33 | the streaming channel |
| Cockpit and UI | none of the above | 71 | flat: briefings, `*_cp` engine loops, menu clicks |

⚠ **A definition without `3D` stays flat even when the animation starts it at a point.** The
loader `FUN_00592c90` sets bit `0x4` of the flag word `+0x0c` when the entry carries `3D` (the
string at `0x0063a020`) or `RANGE`. The play path `FUN_00593840` hands a voice with a position to
the dispatcher `FUN_00597af0` and from there to the software 3D update `FUN_00597c20`, whose first
test (`0x00597c42` to `0x00597c49`) returns 1 when a position is given and that bit is clear.
That return comes before the position copy, the distance, the pan and the `SetVolume` write, and
the caller then plays the voice without falling back to its own flat `SetVolume` (`0x00593984` is
taken only when no position was passed). So neither a distance term nor a pan reaches such a
voice. The non-3D definitions a mission or cutscene starts this way are the cockpit-and-UI class:
the launch cutscenes' `snd_scene1` to `snd_scene5`, the dry-dock crane `snd_mechanicalmove`, the
hook, door and klaxon effects. `WorldSounds` plays them at their `VOLUME` level, unpanned,
wherever the listener stands, and `SoundDefs` reads `RANGE` alone as positional, as the loader
does (no shipped entry has one without the other).

⚠ The original skips the gain write on that path too, so such a voice plays at whatever level its buffer last
held rather than at `VOLUME`. No definition in the class carries `VOLUME`, so both read full
scale on a fresh buffer.

⚠ **`QUEUE` and `3D` never co-occur**, over all 2,766 definitions. Every mission-VO and
combat-voice definition is a radio line, so a callout is heard the same wherever the player is;
placing one in the world is an invention the data does not support. `QUEUE`'s value is how long
the line may wait for a channel someone else holds before it is dropped as stale: 0.5 s for the
combat barks in `COMMON` and the `id<N>` sets (say it now or not at all), 45 s for a mission's own
VO, 85 s for C5/M04's. The parser (`FUN_00592c90`) reads the key into the definition's wait field
and then **adds 0.3 s**; a definition with no `QUEUE` key keeps that field's initial **5.0 s**.
`QPRIORITY` writes a 3-bit priority (bits 10–12) over the file header's `DEFAULT_QUEUE_PRIORITY 3`,
on three definitions in `c3m05` and nowhere else; ⚠ which direction is more urgent is undecoded, so
nothing reads it. ⚠ The tolerance is a deadline on the queue clock, not a budget of busy time:
`FUN_00593a70` stamps the item `clock + wait` (item `+0x38`) the moment it is queued, and the pump
drops it once the clock reaches the stamp (`clock >= stamp`, the `FCOMP` at 0x00593283 with the
`JZ` at 0x0059328b), whether the channel was speaking, in its gap, or idle.
An objective cue reaches the queue in the frame that raises it, so `MissionRadio` starts that
clock at the cue. The cue dispatch and the `STOP_QUEUED_SOUNDS` cancellation are
[objectives.md](objectives.md).

⚠ **There is one queue, and combat voice speaks on it.** A combat line's play call
(`FUN_004afc90`, reached from the talker gate `FUN_004afd00`) is `FUN_00593590(def, 1.0)`, which
hands a non-streamed definition to `FUN_00593b80(def, gain, pos = 0, vel = 0)`. There, the
definition's queued bit (flag word `+0x0c`, bit `0x200`, the `QUEUE` key) routes it to
`FUN_00593a70`, which builds a queue item stamped `now + wait` and inserts it into the single
global list `DAT_00639eac`. The pump `FUN_00593110` holds one item on air at a time
(`DAT_00639eb4`), starts the next only after the current voice stops plus 0.3 s, and skips an item
whose stamp the clock has reached. The position pointer is null on this path, so a combat line is flat, never
placed at the speaker. The remake's `MissionRadio` is that queue: objective cues enter it through
`Cue` and combat lines through `Speak`, both at once.

⚠ **Every line ends in 0.3 s of silence, a chain's own lines included.** When the pump finds the
voice on air stopped (`FUN_00593c90` returns 0), it frees the item and sets the earliest next start
to the queue clock plus 0.3 (`_DAT_00639eb8 = _DAT_00639ea8 + [0x006034ac]`, 0x0059322a, the float
`0x3e99999a`), and selects nothing before that clock. The pump does not ask why the voice stopped;
in the remake a line only ever stops by running out, since `MissionRadio.Stop` is a teardown that
clears the gap with everything else. A chain is no single
item: the group player (`FUN_0059a5d0`, ticked from the pump through `FUN_0059a970`) plays each line
through `FUN_00593590`, so each `QUEUE` line becomes its own queue item, and the gap falls between
the lines of one chain exactly as between two calls. The group player queues a whole chain in one
frame: an entry waits for the line before it to stop only under `PLAY_SOLO` (entry `+0xc`, copied
to the instance's bit `0x20`, read by `FUN_0059a7d0`) or after a `DELAY_PLAY` time (entry `+4`),
and the group parser `FUN_00599f70` reads both, but `sounds.zrd` authors neither. So a call raised
during a chain queues behind all of it, as `MissionRadio` has it. ⚠ What the remake does not keep:
each of the chain's items carries its own `QUEUE` deadline from that frame, so a line behind more
than its tolerance of speech drops alone, where `MissionRadio` judges a chain once, at its start.
`STOP_QUEUED_SOUNDS` (`FUN_005920f0`) walks only
the waiting list, never the item on air, so it neither cuts a line nor skips the gap; `QPRIORITY`
(bits 10 to 12, compared by the insert at 0x00593b50) only places an item in the list, and nothing
preempts the line on air. An item whose stamp the clock has reached is not removed silently: the pump puts it
on air unplayed, frees it a step later, and charges it the same 0.3 s. `MissionRadio` drops a stale
call likewise only on reaching it, and opens the gap for it.

⚠ **The pause screen does not stop the queue.** The queue clock advances by the frame step whenever
the pump's second argument is set, and every caller passes `DAT_0071d558 == 0`: the mission frame
(0x004a0276), the pause screen's frame `0x004a1510` (it updates the dialog the open method
`0x004a13f0` stored at `+0x8`, 0x004a14cd) at 0x004a152a, and the load screen's at 0x004a207e. The
same flag holds `FUN_0045e410`'s timers. Nothing in the executable writes `DAT_0071d558`: its five
references (0x00427cbd, 0x004a0269, 0x0045e411, 0x004a151a, 0x004a206e) all read it, and it is zero
in the image, so the argument is always set. The frame step is `DAT_009ad744`, which `FUN_0059c0c0`
computes from `GetTickCount` every frame of the main loop (0x005ccf55) before the active state's frame
runs, the pause state's included. The open method touches no sound. So under the pause screen the
voice on air plays on, the 0.3 s gap runs out, a stale head item drops on its deadline, and the next
item starts. The mission frame `FUN_004a0220` calls the pump first, ahead of the cutscene hold
`DAT_0071c50c` and the out-of-flight gate on player `+0x91d`, so a cutscene does not stop the queue
either. `MissionRadio` steps on the mission step, and on `GameClock.HeldDt` on a frame a pause or a
cutscene hold stops that step, so it runs on through both.

While an item is on air the engine slots of every aircraft duck ([vehicle.md](vehicle.md), "A
voice line ducks every engine").

Beside the effect/UI sets (`COMMON`, the per-mission `c<x>m<nn>` sets, the `brief_*` and `DIALOG`
sets), 35 sets named `id<N>` carry the combat-voice clips: `snd_id<N>_<TYPE>` →
`VO_id<N>_<TYPE>.wav`, 1,414 defs. Their runtime chain and caveats (defs without WAVs, the
announcer id without defs) are [combat-voice.md](combat-voice.md); the reader is
`CSVM/src/Mech3/Files/CombatVoice.cs`.

⚠ **A positional voice is silenced past 1.1 x its `RANGE` audible distance, whichever path plays
it.** The `RANGE` pair is the attenuation curve alone; the cull sits outside it, in the sound
manager's own 3D update `FUN_00597c20`, which sets the voice to the minimum volume once the
listener is at or past `audibleDist * 1.1` (DirectSound's own -10000, through the voice's
`+0x3c` setter; the compare and the ramp below it read the definition record the voice points at,
`RANGE`'s two floats at `+0x1c` and `+0x20`). In
the band past the audible distance the computed gain is clamped silent as soon as it falls below
that same -10000, so the margin is a quiet tail rather than full volume held longer.
Every weapon voice reaches that routine through one dispatcher, `FUN_00597af0`, and
one keyed-loop helper, `FUN_0045e470`: the player's own gun loop at `0x004884b8`, every other
vehicle's at `0x0041f6fd` (the AI fire decision, which an AI aeroplane and a `mode ship` hull
share), and a turret's at `0x004ab1d9`. So the aircraft loop and the turret voice carry one margin,
not two. `FUN_00597af0`'s other arm, the hardware-3D `FUN_00597b40`, applies no margin of its own,
but the flag it switches on (`DAT_00639cb4`) is zero in the image and its only writer clears it, so
the software path above is the one the retail build runs.

### The gain between the two radii

The same `FUN_00597c20` holds the whole curve, in DirectSound's hundredths of a decibel. Write
`r0` for `RANGE`'s full-volume distance, `r1` for its audible one, `band = r1 - r0`, and take the
listener distance from the emitter (`0x00597dac`, the classic bit-hack square root, so it is an
approximate distance, not an exact one). With `V` the definition's own `VOLUME` as decibels:

| Band | Gain, decibels | Where |
|---|---|---|
| `dist <= r0 + band/8` | `V` | `0x00597e60`, the shelf: the ramp's reference distance is one eighth of the band, so the level holds unattenuated past the full-volume radius |
| `r0 + band/8 < dist < r1` | `V + 10 log2((band/8) / (dist - r0))` | `0x00597e88`, `FYL2X` against `ln 2` then `x 1442.695`, which is `1000 log2` in hundredths |
| `r1 <= dist < 1.1 r1` | `V - 30 - 700 (dist - r1)/r1` | `0x00597e2d`, the constants `7000` at `0x00609424`, `0.1` at `0x006034a8` and `3000` at `0x00609420` |
| `dist >= 1.1 r1`, or a total under -100 | silent | `0x00597e09` against `1.1` at `0x006082e8`; `-10000` is the floor everywhere |

⚠ **The ramp is measured from `r0`, not from the emitter, which is what makes it flat.** Ten
decibels per doubling is steeper per doubling than inverse distance's six, but the doublings are
counted from the shelf, so the level holds far longer in absolute distance: a `RANGE [200, 1200]`
siren is unattenuated to 325 m, 10 dB down at 450 m, 20 at 700 m and 30 at its audible radius,
where the curve is continuous into the tail and reaches the floor at 1320 m. No engine attenuation
model expresses that shape, so `CSVM/src/Mech3/Files/SoundFalloff.cs` computes it and drives the player's
level itself, on every positional path alike: the world's ambient emitters and one-shots, a
weapon's launch and impact one-shots, an aircraft's gun loop and dry cue, a mount's gun voice, and
another aircraft's engine, whine and nitro loops all carry a player with no attenuation
model and no `MaxDistance`, since either would multiply a second curve onto the decoded one.

⚠ **No listener-side term scales the reach: the distance the curve reads is the raw world distance
from the camera to the emitter, and the radii are the authored ones.** Each place such a term could
sit in the retail build has been read and holds none:

- **DirectSound's 3D listener.** The software path `FUN_00597c20` touches only the voice buffer
  (`SetVolume` `+0x3c`, `SetPan` `+0x40`, `GetFrequency`/`SetFrequency` `+0x20`/`+0x44`); no
  listener object, distance factor or rolloff factor is set. The hardware arm that owns a listener
  interface (`DAT_00639cbc`, reached through `FUN_00597b40` and `FUN_00597a00`'s second branch) is
  gated on `DAT_00639cb4`, which is 0 in the image and whose one writer (`0x005923a0`) stores 0.
- **The definition load.** `FUN_00592c90` copies `RANGE`'s two floats into `+0x1c`/`+0x20`
  unscaled (defaults `50`/`400` when the key is absent); its post-load hook `DAT_00639ec8` is null
  on the one load path (`FUN_00592340` passes 0).
- **Where the listener stands.** `FUN_00597a00` copies a 12-float world matrix to `DAT_00639e34`,
  the position landing at `DAT_00639e58`; its caller `FUN_004d31d0` hands it the camera node's own
  world matrix (`+0x44`), at most once per frame. An emitter's position is its `SOUND` node's world origin
  (`FUN_004e0e60`), refreshed by the walk over the world's sound-node list (`FUN_004db750`). Both are in world
  units, as the port's are.
- **Gain multipliers.** The level takes `VOLUME x SoundVolume x` a per-category option level
  (`DAT_00639e8c`, default 1.0 at `DAT_00639e88`; the callback at `0x004803c0` returns the `VOICE`,
  `MUSIC` or `SFX` option level), and `FUN_00593620` clamps any product at or above 1 to 0 dB, so
  none of them can lift a distant voice.

The distance itself is the bit-hack square root at `0x00597dac`, which reads long rather than short
between powers of four, so it cannot add reach either. CSVM reads the radii as authored by
default. One global tuning factor multiplies both radii and the cull that follows them on every
positional path (`SoundFalloff.RangeScale`, default `SoundFalloff.DefaultRangeScale` 1):
`config.json`'s `sound.rangeScale` sets it, `--sound-range-scale=` wins over that
(`docs/cli.md`), and the `sound` log prints the factor a run played at. The per-sound `range`
factors of a pack override and of `config.json` ([sound packs](#sound-packs)) multiply a single
definition's radii beneath it.

⚠ **`VOLUME` converts on the same ten-decibels-per-doubling scale, not the usual `20 log10`.**
`FUN_00593620` returns 0 at or above 1, `-10000` at or below `2^-10`, and `1000 log2(gain)`
between, so the `0.8` four of the gasbag explosions carry is 3.2 dB down rather than 1.9.
`SoundFalloff.VolumeDb` keeps that scale above 1 rather than clamping, a remake-only departure that
only a [volume override](#sound-packs) reaches: no shipped definition carries more than 1
(`world-sound-falloff` pins it).

⚠ **An aircraft's weapon cues are in the positional class, not the cockpit one.** Every caliber's
`LOOPED_SOUND_NAME` (`snd_30cal` through `snd_70cal`, plus `snd_turretgun` and `snd_chaingun`)
carries `3D` + `LOOPED` + `RANGE`. The `NO_AMMO_WARNING` cue `snd_emptyclip` carries `3D` and
`RANGE [80, 800]` but no `LOOPED`, a dry trigger being one click. So a gun
loop is a point in the world, which is what the remake plays it as: the pilot's own guns stay flat
because that is what the pilot hears, and every other aircraft's come from its own position, culled
at the 1.1 x above. Those distances are short, 150 m for a 30-cal (165 m with the margin) against
800 m for the dry cue, so traffic firing 300 m off is inaudible by the data's own numbers.
⚠ **The flags say a definition MAY be positional, not that the original placed it.** The original's
fire path hands its firing loop the aircraft's own position every tick, and hands the dry cue no
position at all, which its play entry takes as flat ([weaponFire.md](../org/weaponFire.md)). ⚠ Nothing here
authorises a pitch term: `RANGE` is a gain model, and `CAP-09` measured no Doppler on the original's
world emitters at all.

⚠ **A turret's gun voice is a different cue on a different clock from an aircraft's.** It is the
`ai.zrd` entry's own `SOUNDS.CANNON` (`snd_chaingun`, `RANGE [30, 200]`) rather than its weapon's
`LOOPED_SOUND_NAME`, it plays from the firepoint the round just left, and it is held by a 0.5-second
lease each shot renews instead of by a trigger, so a mount firing slower than that lapses between
rounds. Eleven of the 42 shipped entries reach neither gate and fire silently, the turret trucks
among them. `snd_turretgun` belongs to `wep_23`/`wep_29` and is reached only through the vehicle fire
path, which is what a patrol boat and a turret truck run ([turrets.md](turrets.md)).

Each plane def names its own engine loop via `engine_sound` / `cockpit_engine_sound`
(see [vehicle.md](vehicle.md)), e.g. `engine_sound snd_bloodhawkengine` → bloodhawk.wav.
`damaged_engine_sound` is an array of swap candidates for that same slot (`snd_damagedengine`
install-wide), not a second loop blended over it; the entry's two floats are a pitch-multiplier
range drawn once per swap. See vehicle.md.

### A weapon's own sounds

A weapon's `FIRE` and `IMPACT` `SOUND` bindings play through the same play entry as a world
one-shot, at a call gain of 1.0 and at a world point, so their level is the definition's own
`VOLUME` plus the distance bands above, with no weapon factor on top. ⚠ The `FLYOUT` binding's
call site (a bomb's whistle, a torpedo's run) is not decoded; the remake plays it by the same rule.

- **Launch.** The projectile spawn `FUN_005aef40` plays the `FIRE` row's sound (weapon `+0xc4`
  indexed by `+0xe8`) as `FUN_00593b80(def, 1.0, round position, 0)` (the push of `0x3f800000`
  beside the call), the position being the round's own launch point.
- **Impact.** `FUN_005ad100` picks one of the row's sounds by `rand()` and calls
  `FUN_00593b80(def, gain, hit point, 0)` at `0x005ad14e`, the hit point being the hit record
  `+0x0c`; its caller `FUN_005ac7a0` passes the gain `1.0` (`0x005ac91f`).
- **The play entry.** `FUN_00593b80` multiplies the definition's `VOLUME` (`+0x18`) by the category
  level and by that gain and hands the product, with the position, to `FUN_00593680`, which converts
  it on the `VOLUME` scale (`FUN_00593620`) and passes both to `FUN_00593840`. From there a positional
  definition takes the bands above and a definition without `3D` takes no distance term at all.

`ProjectilePool.OneShotGainDb` is that rule: `SoundFalloff.VolumeDb(VOLUME)`, plus
`SoundFalloff.AttenuationDb` at the session's range scale for a `3D` definition, plus the
splitscreen share. The distance is to the nearest human pilot, not the camera. The pool's players
are `AudioStreamPlayer3D`s placed at the launch or hit point with the attenuation model `Disabled`,
`panning_strength` 1 for a `3D` definition and 0 without it, the shape `WorldSounds` gives a world
one-shot. So a weapon one-shot pans as a world voice does, by the engine's stereo law against each
pane's own listener (the last row of the table below), where the original applies the `SetPan`
rule of that row against the one listener matrix `FUN_00597a00` holds. Every weapon one-shot the shipped data binds carries `3D` and
`RANGE` and no `VOLUME`, so each plays at 0 dB inside its shelf, which is the original's level.
Past the shelf the level follows the bands at the session's range scale. At the default of 1, the
original's, before the category level, in decibels:

| Sound, `RANGE` | distance | level |
|---|---|---|
| `snd_missile_sm` launch, `[200, 1000]` | 600 m | -20.0 |
| `snd_missile_sm` launch, `[200, 1000]` | 1000 m | -30.0 |
| `snd_missile_explode` burst, `[1000, 2600]` | 2000 m | -23.2 |
| `snd_exp_hit*` burst, `[600, 2400]` | 1000 m | -8.3 |
| `snd_grnd_bullet` gun hit, `[80, 800]` | 300 m | -12.9 |
| `snd_grnd_bullet` gun hit, `[80, 800]` | 600 m | -25.3 |
| `snd_ricochet*`, `[20, 200]` | 150 m | -25.3 |
| `snd_ricochet*`, `[20, 200]` | 300 m | silent |

### The whole level path, retail against the remake

The two builds run the same curve under different mixers. Read end to end, from the definition's
`VOLUME` to what one speaker is driven with, they stand within about four decibels of each other,
and the only divergence that favours the retail build is three of those.

| Stage | Retail | CSVM |
|---|---|---|
| definition level | `1000 log2(VOLUME x SoundVolume x category)` hundredths of a decibel, `FUN_00593620` called from `FUN_00597c20` and from the play entry `FUN_00593b80` | `SoundFalloff.VolumeDb`, the same ten-decibels-per-doubling conversion |
| distance | the bands above, added in hundredths at `0x00597e98` (the ramp) and `0x00597e47` (the tail) | `SoundFalloff.AttenuationDb`, the same bands |
| category level | `SfxVolume` 0.5, `MusicVolume` 0.65, `VoiceVolume` 0.75 as shipped (`FUN_0043fb50`, `0x3f000000` / `0x3f266666` / `0x3f400000`), chosen by the classifier at `0x004802e0`, whose tokens `NOROGUE`, `WINGMAN`, `VOICE`, `MUSIC`, `SFX` and `OPTIONAL` set bits 1, 2, 4, 8, 0x10 and 0x40 of def`+0x10`, read by the level callback at `0x004803c0` (installed at `0x004a811d`) | the `Effects`, `Music` and `Voice` buses at `20 log10(level/100 x master/100)`, `Utils/AudioMix.cs`, shipped at `Effects` 50, `Music` 77 and `Voice` 98 out of 100 |
| summed output | DirectSound's software mixer; whether and how it saturates the summed buffer is not measured | an `AudioEffectHardLimiter` on bus 0 (ceiling -0.3 dB, release 0.5 s), ahead of the fader |
| output gain | `SoundVolume`, default 1.0 (`FUN_00591af0`) | bus 0, the developer `--volume=` |
| per-voice ceiling | the play call's own gain through the same product, voice`+0x24`; a `SOUND` node plays at gain 1.0 (`FUN_004e0d60` passes `0x3f800000`), so it never bites | none |
| write | `IDirectSoundBuffer::SetVolume`, vtable `+0x3c`, floored at `-10000` | `AudioStreamPlayer3D.VolumeDb`, the level at the listener while the attenuation model is `Disabled` and `MaxDistance` is 0 |
| stereo | `SetPan`, vtable `+0x40`, `1600 x (offset . listener right axis) / dist` (`0x00597df8`, scale at `0x00609428`): the FAR channel loses up to 16 dB and the near one loses nothing, so a voice dead ahead drives both channels at the level above | the engine's own stereo law, cosine of half the azimuth at `panning_strength` 1, which is constant power: both channels 3.01 dB down dead ahead and astern, the near channel at the full level abeam and the far one silent |

⚠ **The limiter on `Master` is a remake-only departure.** At the shipped levels a combat voice line
reaches about 0 dB on `Voice` by itself, so any weapon or engine sound under it carries the sum
past full scale: an eight-plane Dogfight recorded with `--write-movie` peaks 4.1 dB over it on
`Master`, and `Effects` alone passes it once; in four-seat splitscreen `Effects` alone stands up to
2.8 dB over it. Without the limiter Godot clamps that sum sample by sample where it converts the
float mix for the driver (`AudioServer::_driver_process`, the buffer both the WASAPI driver and
the movie writer receive), a hard clip; the 4.1 dB was measured through the movie writer. The
limiter acts only while the sum stands above its ceiling, so the balance between categories holds
only below it. While it acts it ducks the whole sum, voice lines included: in the eight-plane run
a limited second carries 1.9 to 2.6 dB less energy than unlimited, and four-seat splitscreen keeps
the output at the ceiling for most of its first 14 s. Splitscreen's summed `Effects` level is
therefore part of the splitscreen weapon balance, which has to be tuned against this limiter.
A raised Effects level drives it harder: every Effects reading here is 6 dB hotter at Effects 100. Its release is 0.5 s rather than the engine's 0.1 s default because the engine's limiter
leaves a residual gain reduction after each over, about 0.3 dB at 0.1 s and 0.07 dB at 0.5 s. The
measurement is `analysis/effects-mix-clipping/FINDINGS.md`.

⚠ **The shipped levels keep the original's balance between categories, not its slider positions.**
The callback at `0x004803c0` takes `VoiceVolume` for bit 4 (getter `0x004405d0` at `0x004803ea`),
`MusicVolume` for bit 8 (`0x00440610` at `0x00480406`), 1.0 for bit 0x20 and `SfxVolume` for bit
0x10 (`0x00440650` at `0x00480439`); bit 1 can return 0 through `0x0049ca50`, and a definition with
none of them falls through to `VoiceVolume` (`0x00480450`). The loader `FUN_0043fb50` registers
each level under its name (`SfxVolume`, `MusicVolume`, `VoiceVolume`, with `SfxOn`, `MusicOn` and
`VoiceOn` beside them) and writes the defaults before the registry load lays a saved value over
them (`docs/org/input.md`). On the original's ten-decibels-per-doubling curve the defaults are
-10.00, -6.21 and -4.15 dB, so music stands 3.79 dB and voice 5.85 dB over effects. The remake's
bus converts on `20 log10`, so 50, 65 and 75 would give gaps of 2.28 and 3.52 dB. `Effects` keeps
50, whose gain of 0.5 is the `SfxVolume` the engine voice duck compares against
([vehicle.md](vehicle.md)), and `Music` 77 and `Voice` 98 stand 3.75 and 5.85 dB over it. The
whole mix then sits 3.98 dB over the original's, as the siren comparison below measures for
effects. `Master` has no counterpart among the original's options; the nearest is `SoundVolume`
(1.0), which no menu row sets. A level a player has saved keeps its value: a moved default reaches
only an options file that never carried that level.

⚠ **A definition's category is its own `SETS` flags, and a definition with none plays at the Voice
level.** The startup at `0x004a8104` to `0x004a811d` installs the classifier `0x004802e0` (slot
`DAT_00639ebc`), the gate `0x00480370` (slot `DAT_00639ec4`, which reads bit 0x40) and the level
callback `0x004803c0` (slot `DAT_00639ec0`). The definition loader `FUN_00592c90` calls the
classifier at `0x00592f0d` with the definition's own entry, the record its `3D`, `LOOPED` and
`HIGH` tests read through the same key lookup `0x0057a090`, and stores the bits at def`+0x10`
(`0x00592f12`). The play entry `FUN_00593b80` hands def`+0x10` to the callback at `0x00593bf3`,
and a zero return, the category's `On` switch (`VoiceOn` through `0x004405b0` for bit 4 and the
fall-through, `MusicOn` `0x004405f0`, `SfxOn` `0x00440630`), drops the play at `0x00593bfa`.
`SoundDef.Bus` is that rule: `VOICE` before `MUSIC` before `SFX`, and Voice for none. Of the 2,766
shipped definitions every positional one carries `SFX`, as do 42 of the 71 flat cockpit-and-UI
ones, the `*_cp` engine loops and menu clicks among them, so those stay on `Effects`. The 29 flat
ones with no category are the 24 `briefing_*` narrations and the launch cutscenes' `snd_scene1` to
`snd_scene5`, and 2,536 of the 2,538 radio lines carry none either. The briefings and the radio
play on `Voice` (`MenuAudioService`, `MissionRadio`), and `WorldSounds` plays each player on its
definition's bus, so the five cutscene lines play on `Voice`. ⚠ Those five reach the original's
play path with a position and no `3D`, so their gain write is skipped
([above](#which-channel-a-definition-plays-on)) and the Voice level never reaches the buffer; what
they keep from the category is the `VoiceOn` switch. The one queued definition carrying `SFX`,
`snd_taxiway`, is named by no data file and no string in the executable.

⚠ **No term in that chain changes the reach, so the default range scale is 1.** The police siren
(`RANGE [200, 1200]`, no `VOLUME` key) with both mixers at their maximum, in decibels at the near
channel:

| distance | retail | CSVM, dead ahead | CSVM, abeam |
|---|---|---|---|
| 250 m, inside the shelf | 0.00 | -3.01 | 0.00 |
| 700 m, mid band | -20.00 | -23.01 | -20.00 |
| 1200 m, the audible radius | -30.00 | -33.01 | -30.00 |

At the shipped levels instead (retail `SfxVolume` 0.5, CSVM `Effects` 50 under `Master` 100) the
retail column reads -10.00, -30.00 and -40.00 against -9.03, -29.03 and -39.03 dead ahead, because
the two option curves differ: the retail slider converts on the `VOLUME` scale above and the bus on
Godot's `20 log10`, so the same slider position stands 3.98 dB louder here. The train
(`RANGE [600, 1200]`) reads the same offsets at 650, 900 and 1200 m, the law and both mixers being
shared. So the measured spread over the whole chain is 3.01 dB against the remake and 3.98 dB for
it. ⚠ The one number not measured here is the decoded PCM amplitude against what
DirectSound gets from the same archive: both builds read `soundsh`, whose `PLAYBACK_FORMAT HIGH` is
the 22050/16/1 the reader produces, and `WavFile` applies no gain of its own, but the samples have
not been compared.

### A definition is pitched only when it carries FREQUENCY

⚠ **The flag is a capability on the buffer, not a hint, and a definition without it plays at its
WAV's own rate whatever pitch the caller computes.** `FUN_0059b950` builds the definition's master
buffer, and the `DSBUFFERDESC` it fills gets `DSBCAPS_CTRLFREQUENCY` (`0x20`) only when the flag
byte at def+0xc has bit 5 set (`TEST AL,0x20` at `0x0059b9c6`, `OR` at `0x0059b9ca`, the create at
`0x0059ba0b`); the bit is what the `FREQUENCY` token sets in the parser `FUN_00592c90`. Every
voice is a `DuplicateSoundBuffer` copy of that master (`FUN_00593490` at `0x00593520`, master
handle at def+0x54), and a duplicate inherits the master's caps, so the capability is decided once
per definition and no voice can opt back in.

The write itself is `FUN_00597740`: it forms `(int)(def[+0x2c] * pitch)`, where def+0x2c is a float
holding the WAV header's own `nSamplesPerSec` (stored at `0x0059bbd1`), clamps the result to
**55200 Hz** (`0xd7a0`, at `0x005977f5`) and **4000 Hz** (`0xfa0`, at `0x00597803`), and calls
`IDirectSoundBuffer::SetFrequency` (vtable +0x44) at `0x00597813`. On a buffer created without the
control that call returns `DSERR_CONTROLUNAVAIL`, which the error decoder `FUN_005992c0` names and
`zsnd_parm.cpp:315` logs; the loop keeps playing, unpitched. Since every shipped WAV is 22050 Hz,
those two bounds are a playback-rate multiplier of 0.181 to 2.503.

⚠ **The shipped engine loops split on this flag, and the damaged one is on the wrong side of it.**
All eleven `engine_sound` definitions carry `FREQUENCY`, so the throttle curve reaches them.
`snd_damagedengine` (`engine_damaged.wav`, `LOOPED 3D SFX RANGE [130, 420]`) does not, and neither
does any `*_cp` cockpit loop, so the drawn damaged-engine multiplier and the throttle curve are
both refused and those loops run at 22050 Hz flat. A port that applies the multiplier anyway runs
the damaged engine roughly half an octave under the original. The multiplier's own decode is
[vehicle.md](vehicle.md#what-makes-an-airframe-damaged).

## Sound groups

A sibling of `SETS`: the weighted random sound groups a one-shot `SOUND` animation event resolves
through when it names a group instead of a plain `snd_*` definition. The combat/destruction
one-shots go through these, `air_mixed_exp_sg`, `ground_mixed_exp_sg`, `plane_destroy_sg`,
`bullet_hit_sg`, `bullet_warning_sg`, `window_hit_sg`. Parsed by `SoundDefs.LoadGroups`.
⚠ The last three are the incoming-fire set, and two of them are named in `player.json` rather than
by a `SOUND` event: which one plays on a hit, that all of them play flat despite `snd_ricochet1-4`
carrying `3D`, and which interval opens a canopy hole are in
[weaponFire.md](../org/weaponFire.md), "The incoming-fire cues".

Entry shapes (all start with the group name):

```
[name, "DYNAMIC_WEIGHTS", factor, [member], [member], …]          -- uniform members + recency
[name, "MUSIC", "DYNAMIC_WEIGHTS", factor, [member], …]           -- as above; a music category
[name, [member, "WEIGHT", w], [member, "WEIGHT", w], …]           -- explicit per-member weight
[name, [dialogueRoot, [line], [line], …]]                         -- a VO chain, NOT a weighted group
```

- **`DYNAMIC_WEIGHTS factor`**, the `factor` (0.5 everywhere it appears) is a **recency scalar**:
  the member returned last has its weight multiplied by it on the next pick, so the same clip is
  less likely to repeat back-to-back. Members are single-element lists, each weight 1.
- **Explicit `WEIGHT`**, `snd_plane_die`/`snd_plane_dmg` give each member its own weight and no
  recency decay; their `snd_nothing` at 0.7 is a 70% chance of silence.
- **VO dialogue chains** (`snd_assignments`, `snd_HI1*`; 222 groups) nest a list where a weighted
  member's name would be: `[firstLine, [line], [line], …]`, an ordered sequence of snd names.
  They contribute no weighted member; the parser keeps them as `SoundGroup.Chains`, `MissionRadio`
  speaks them in order as one radio call, and `WorldSounds.Prewarm` decodes their lines. No chain
  group mixes chains with weighted members, and each holds exactly one chain (2–13 lines). Every
  line of every chain an objective cues is a `QUEUE` definition; not one is `3D`. A group with neither
  members nor chains is not registered. A `SOUND` event may name a chain as well (C4's `snd_RM1Rescue`,
  `snd_RM3AnimDock`, `snd_RM3Drop`, `snd_RM3SwanDown`, `snd_RM4Dock`); the library routes any
  `QUEUE` definition to the one queue whoever plays it, so a film's chain speaks on the radio.
  Music `*_sg` groups parse but no `SOUND` event names them:
  music is cued by name from the missions' `objectives.zrd` and from the menu scripts, not by an
  animation event (see [The music channel](#the-music-channel)).
- **Combat-voice variant groups**: 466 entries named `snd_<FAMILY>-A_id<N>_random`
  (`DYNAMIC_WEIGHTS 0.5` over one pilot's `-A/-B/-C` takes of one family), the data's own answer
  to how a take is picked; see [combat-voice.md](combat-voice.md).

A `SOUND` event's NAME is resolved against `SETS` first, then `SOUND_GROUPS`: `air_mixed_exp_sg`
picks one of `snd_exp_hit1/2/3/3a/5`, each of which is an ordinary `SETS` entry
(`snd_exp_hit1` → `explosion_1.wav`). See [anim-definitions.md](anim-definitions.md) for the
`SOUND` vs `SOUND_NODE` distinction (only the latter is ambient looping world audio).

## The music channel

`MUSIC` is a routing flag, not a label. A `SETS` definition carrying it, or one whose WAV name
starts with `mu`, plays on a single streaming channel; so does a `SOUND_GROUPS` group whose name
starts with `mu`. ⚠ It selects the streaming channel and nothing else: what a definition without
it plays on is decided by `3D` and `QUEUE`, not by the absence of `MUSIC`
([which channel a definition plays on](#which-channel-a-definition-plays-on)). The 33 `music_*.wav` tracks in
`soundsh`/`soundsl` are reached through seven groups (`music_prebattle_sg`, `music_battle_sg`,
`music_battlesuccess_sg`, `music_missionsuccess_sg` and the three `*obj_sg` stingers) plus the
plain definitions `snd_music_splash`, `snd_instantaction` and `snd_spicyairtales`.

The channel holds one track: a new cue hard-cuts the old one, a cue for the track already playing
is ignored, and nothing crossfades. Which of the six numbered variants plays is the group's own
weighted-random pick, not a chapter or an act; the two-take stingers alternate instead. Only
`battle1-6` carry `LOOPED`, and the resolver forces prebattle to loop as well.

The runtime behind all of that, including the battle timer, the fade rates and which tracks ship
with no trigger at all, is [`org/music.md`](../org/music.md).

## Player curves

The first two are clamped two-point ramps `(inStart→inEnd maps outStart→outEnd)`; the third is
authored as one but does not run as one:

| Block | Meaning |
|---|---|
| `engine_sound` | pitch 0.6→1.0 over throttle 0.1→1.0; volume flat 1.0 |
| `prop_sound` | the **overspeed dive whine**: volume 0→0.5 over speed 1.0→1.1× `fd_speed`, pitch 0.65→1.25 over 1.0→1.2×. Drives the engine audio's second slot, whose definition is the vehicle def's own `prop_sound` key |
| `rattle` | `snd_planeshake`, the airframe rattle: authored as volume 0→1 over speed 1.0→1.2× `fd_speed`, **run as a gate**. Only `speed_range`'s first value reaches a reader; the loop is silent below `1.0× fd_speed` and at full level, the engine slot's own, from there upward |

⚠ **The rattle's ramp is authoring the game ignores, and re-adding it silences the loop.** The
`volume_range` pair and `speed_range`'s second value are parsed into globals with no read xref
anywhere in `crimson.exe`, so a port that evaluates the ramp plays the rattle at a few percent of
level through every speed a dive reaches. Addresses, the gate's own three conditions and the
hardcoded call gain: [`org/shakes.md`](../org/shakes.md#the-rattle-sound-is-a-gate-at-full-level-not-the-authored-ramp).

⚠ **The whine never sounds in the retail install, and `snd_enginewhine` is not its WAV.** The
second slot's definition comes from the vehicle def's `prop_sound` string key; no shipped def
authors it, the field has no compiled default, and `snd_enginewhine` appears as a literal nowhere
in `crimson.exe`. The curves above are still read, and would drive the slot if a def ever named
one. A spectral comb in a reference dive recording was previously read as the whine mixed 12–18 dB
under the engine; that reading is refuted. What moves the engine note in a dive is the engine
slot's own **manoeuvre and attitude** terms, decoded in
[vehicle.md](vehicle.md#the-engine-slots-pitch-and-gain-are-not-throttle-alone). ⚠ Not a
speed-driven term, which this page said before the expression was read: the quantity is angular
velocity, and airspeed reaches the engine slot nowhere.

## Enhanced Sound

A remake-only remix of the original's own sounds, chosen on the AUDIO page apart from the graphics
mode (`Utils/SoundModeSetting.cs`). Original Sound plays everything above as decoded. Enhanced
Sound changes four things, in every view, by the amounts in `CSVM/data/enhanced_sound.json`
(`Flight/Audio/EnhancedSoundTuning.cs`); every amount is a TUNE, owed a listen at the controls.
The sound lab (`--sound-lab`, Shift+F9 in flight, `docs/controls.md`) moves each one live and
saves the file. A [sound pack](#sound-packs) may override them.

| Field | What it moves | Original Sound | Range read |
|---|---|---|---|
| `enginePitchIdle`, `enginePitchFull` | the own engine slot's pitch at `engine_sound`'s two throttle points (0.1 and 1.0) | 0.6, 1.0 | 0.181 to 2.503 |
| `engineGainIdle`, `engineGainFull` | the same slot's curve gain at those points | 1.0, 1.0 | 0 to 4 |
| `bulletHitGain` | a multiplier on `bullet_hit_sound`'s own `VOLUME`, a round on the player's own aircraft | 1 | 0 to 4 |
| `canopyHitGain` | the same on `window_hit_sg`, a canopy hole opening | 1 | 0 to 4 |
| `hitConfirmSound` | the `SOUND_GROUPS` entry the hit confirm draws | `bullet_hit_sg` | any group name |
| `hitConfirmGain`, `hitConfirmPitch` | the hit confirm's gain over the member's `VOLUME`, and its pitch scale | 1, 1 | 0 to 4, 0.181 to 2.503 |
| `hitConfirmInterval` | the least sim time between two hit confirms on one pilot's mix | 0.1 s | 0 to 2 s |
| `windGainSlow`, `windGainFast` | the wind's gain at 0.3 and at 1.2 of rated max speed (`fd_speed`) | 0, 0 | 0 to 4 |
| `windPitchSlow`, `windPitchFast` | the wind's pitch at those two speeds | 1, 1 | 0.181 to 2.503 |

The wind is the own rattle loop (`rattle`, `snd_planeshake`) opened early: between the two speeds
its gain rises with the square of the span and its pitch linearly, and one rad/s of turn adds 0.26
of the span. The loop plays at the larger of that gain and the decoded gate's, so past rated max
speed it stands at full level as under Original Sound. A voice line ducks the wind with the
engines. ⚠ It is one player on purpose: the shipped `nujetwind.wav` (`snd_jetwind1`, named by
nothing) is `plane_shake.wav` byte for byte, so a second loop would play the same recording twice.

The engine fields replace only the curve's two outputs. The turn-rate and climb terms still add to
the parameter, the clamp still holds it to 1.5, and the boost still pins it, so the decoded
manoeuvre lift rides the wider span; with a gain span, the turn-rate term into volume that is inert
on the shipped flat curve takes effect. Under Enhanced Sound the cockpit loop takes the pitch
whatever `cockpitEnginePitch` says, overriding that saved setting. The remix reaches the healthy
loop alone: the damaged loop, every AI engine and the voice-line duck's level compare all stay on
the decoded curve.

The hit confirm is its own option (Hit Confirm) in either mode: never set, it is on under Enhanced
Sound and off under Original Sound. It sounds on the gunner's own flat mix when a human pilot's
gun round strikes an aircraft hostile to that pilot (`Flight/Airframe/HitConfirmCue.cs`), never on a
miss, a ground target, a friendly aircraft or a bot seat's round. Only a seat flown on the machine
that resolves the strike carries a mix to play it on. A network guest's strike on an AI aircraft is
resolved on the host (`Session/World/NetWorldLink.cs` routes it there), where the guest's seat has
no mix, so a guest hears no confirm on AI aircraft. The
original has no confirm cue. Its guns' own `player` impact rows bind `bullet_hit_sg` (`wep_23`,
`wep_29`, `wep_30` to `wep_73`, `wep_130` to `wep_170`; `wep_00` to `wep_04` and `wep_13` leave the
slot null), a ricochet played at the struck aircraft with `RANGE [20, 200]`, so a gunner past its cull
(220 m at the authored radii) hears nothing of the hit. A field the file leaves out, or carries out of range, reads Original
Sound's value and is logged; the reader lays a file over any baseline, so an override file can
carry only the fields it changes.

Enhanced Sound also gives the Spruce Goose (C2/M01, C5/M03) its own engine. The common set
defines `snd_spruce_start` (`spruce_engine_start.wav`, 5.1 s) and `snd_spruce_loop`
(`spruce_engine_loop.wav`, 4.7 s), both `LOOPED`, `3D`, `RANGE [430, 1620]`, in both sound archives
(`soundsh`, `soundsl`). No anim definition, zrdr or compiled, names either, and `crimson.exe` holds
neither string, so the original never plays them: the Goose's one engine emitter is
`sprucegoose`'s `g_enginesound`, a `SOUND_NODE` of `snd_zepengine` (`RANGE [100, 300]`,
`VOLUME 0.75`) on its `healthy` node, called by `free_the_goose`. Under Enhanced Sound that emitter
plays `snd_spruce_loop` at its own `RANGE` and the default `VOLUME` of 1, and each of
`start_gengine1` to `8`'s one-shot `snd_propstart` at `g_engine1` to `8` (nodes under `sprucegoose`)
plays `snd_spruce_start` once; every zeppelin's `snd_zepengine` is untouched.

The file's `swap` block says so, `{ host: { named: replacement } }`:

```json
"swap": { "sprucegoose": { "snd_zepengine": "snd_spruce_loop", "snd_propstart": "snd_spruce_start" } }
```

A sound whose definition name is a key, emitted at a node under the host gamez node, a
`SOUND_NODE` emitter or a one-shot `SOUND` at its `AT_NODE` (or its anchor), plays the replacement's
definition whole: its WAV, `RANGE`, `VOLUME` and `3D` flag. A `LOOPED` replacement heard as a
one-shot plays once. `Mech3/Scene/WorldSounds.cs` reads the block once per world build and decodes each
replacement beside its key at the prewarm. A missing block swaps nothing, and a malformed entry
warns and is skipped. The file's `volume` and `range` blocks, the form the
[sound pack](#sound-packs) override's Volume and range row gives, scale both Goose sounds (shipped
at 1); they apply under Enhanced Sound alone, and a pack's entry replaces the shipped one of its key.

## Hits on a zeppelin

The original answers a gun round on a zeppelin with its weapon row's one sound, `snd_grnd_bullet` for nearly every gun, a dull thud
below about 100 Hz, whether the round costs the hull anything or not. In a recording of the mix 43 m from a running
Pandora it rises above the engines' own sound in no band. CSVM keeps it for every round. A remake-only rule
(`CSVM/src/Session/World/HullHits.cs`, `CSVM/src/Effects/HullHitSounds.cs`) lays a second sound over it, in both sound modes and everywhere but in a story mission:

| The round struck | Sound | From |
|---|---|---|
| A gas bag, at a cost | `hull_rip1` to `3`, a cloth tear of 0.24 to 0.38 s | synthesised in code at the world's build: short noise bursts through a rising band-pass, from fixed seeds |
| Any other part with hit points, at a cost | `hull_clank` | the installed `snd_metalbang` from 0.13 s in, at about 1.6 times its speed |
| A hull at no cost: an armored gas bag, a part with no hit points, a dead part, a hull of the round's own side, a prize that has struck its colours | `hull_knock`, a dull blow of 0.16 s | synthesised in code: two damped tones at 760 and 430 Hz, 6 to 9 dB above the same engines |

All three play with `snd_grnd_bullet`'s definition (`3D`, `RANGE` 80 to 800, the effects channel), at most one of each every
0.05 s, on eight players that take turns.

- `snd_metalbang` is a crane arm's sound in the original, and nothing a pilot is warned by. The `snd_ricochet*` group is not used:
  it tells a pilot that their own aircraft is struck ([../org/weaponImpact.md](../org/weaponImpact.md)). `snd_bullet_hit`
  is a noise burst that a rip would be mistaken for.
- The original ships no sound of cloth, and neither the thud nor `snd_metalbang` gives a dull knock over the engines when pitched. The repository adds no recording for either, so `credits.txt` has no entry.

## Sound packs

A remake-only folder of replacement recordings, heard under Enhanced Sound alone
(`Extraction/HdSounds.cs`, over the same pack enumeration as the HD texture and model packs).

| Rule | Value |
|---|---|
| Folder | `Mods/HDSounds` under the data root by default, with the older `HDSounds` read before it; `sounds.hd` in `config.json` or `--hd-sounds=<folder>` names another, and an empty name reads none. A `--det` run reads none unless the flag names one. |
| Packs | Each zip or subfolder in the folder is one pack, read in name order with its own top folder dropped; a later pack wins a name. A loose file at the folder's root is no pack. |
| Name | A file replaces the original WAV of its file name, as `SETS` names it (`snd_exp_hit1` plays `explosion_1.wav`, so `explosion_1.ogg` or `Explosion_1.WAV` replaces it). Case, extension and the folders inside a pack are ignored. ⚠ The menu screens' cues are not replaceable: `Launch/MenuAudioService.cs` reads them straight from the UI archive, past the pack. |
| Formats | WAV, mono or stereo (PCM 8, 16 or 24-bit, 32-bit float, MS ADPCM, plain or extensible, though an extensible file holding 24-bit samples in 32-bit words is refused), and Ogg Vorbis, told apart by the file's first bytes. A file that is neither, has more than two channels, or fails to decode, is skipped with a warning and the original plays. |
| Override | A pack's top-level `enhanced_sound.json`, in the shipped file's form, lies over the shipped [Enhanced Sound](#enhanced-sound) values field by field, so it carries only what it changes. The last pack's override wins whole; two are not layered. |
| Volume and range | The override's `"volume": { "<snd name>": factor }` multiplies that definition's `VOLUME`, and `"range": { "<snd name>": factor }` both its `RANGE` radii, for example `"volume": { "snd_missile_sm": 2 }` for the rocket launch (2 is +10 dB on the [`VOLUME` scale](#the-gain-between-the-two-radii)). A key is a WAV name as a pack file names it (`explosion_1`, `Explosion_1.wav`), reaching every definition that plays it, or a `SETS` definition name, which reaches that definition alone. A factor above 1 may raise a sound past full volume. An unknown name or a non-number warns and is skipped. The shipped file's own `volume`, `range` and `swap` blocks apply too, and the override's entry replaces the shipped one of the same key (a `swap` key is a host and a named sound). `config.json`'s `sound.volume` and `sound.range` blocks, same keys, multiply on top in any sound mode. |

Only the stream is replaced. The definition that plays it keeps its `VOLUME` and `RANGE` (unless
the override's blocks scale them), its channel and `FREQUENCY` capability, and a group keeps its members and weights, so a replaced group member
plays at its slot's authored gain. A pitch is a multiplier on the file's own sample rate, inside
the same 0.181 to 2.503 bounds, so the engine's throttle curve moves a 44.1 kHz recording exactly
as it moves a 22050 Hz original. ⚠ A replacement for a definition without `FREQUENCY` still plays
unpitched, as the original does. The cockpit loop's throttle pitch, a remake rule (see
[Enhanced Sound](#enhanced-sound)), reaches a replaced cockpit loop the same way.

Original Sound reads nothing from a pack: every stream is the archive's, and its hit confirm uses
the shipped file's values without the override. Switching the sound mode mid-flight reaches the
sounds a flight looks up at each play at once: a hit's group cue and a round's fire and impact
sounds (`FlightAudio.PlayGroupCue`, `ProjectilePool.PlaySound`). The first play of a pack file
after the switch decodes it then. The streams a flight holds from its build, the engine and gun
loops, the crash and prop-stop one-shots and the world's sounds, change from the next flight. The sound lab over a pack
with an override starts from the shipped values with the override over them, and Save writes the
override file alone: the fields it already held, and any field moved off the shipped value. An
override inside a zip is read, and the lab's Save is off for it.

## Subtitles

The original captions no voice line, and its archives carry no transcript. The remake reads one
from `<dataRoot>/Mods/Subtitles`, after the older `<dataRoot>/Subtitles` (`config.json` key `subtitles`; a `--det` run reads none): every
`*.json` file in that folder, and every `*.json` inside a `*.zip` there (at any depth, so a zip may
keep its own top folder). Files and zips load in name order, and a zip's files in name order
within it; a later file's entry replaces an earlier one. A subfolder is not read. Each file is one
object keyed by WAV name:

```json
{
  "VO_c1-HA-m1_Betty_12.wav": { "speaker": "Betty", "allegiance": "friend", "text": "The words of this clip." },
  "VO_id12_HIT.wav": { "text": "A combat bark, with no name shown." },
  "c1-HA-m1_briefing.wav": { "segments": [
    { "start": 0.0, "end": 2.4, "speaker": "Zachary", "allegiance": "friend", "text": "A first sentence." },
    { "start": 2.6, "end": 3.4, "text": "A reply nobody is named for." } ] }
}
```

A key matches as a pack's sound does: the file name's stem, without case or extension. `speaker`
is optional. A combat bark (`VO_id<N>_*`) is one voice actor's take shared by every pilot of an
accent, so its entry names nobody: the caption names the aircraft speaking it, as its marker and
kill line do. That is a network player's callsign, else the roster pilot, the airframe's title or
the plane. A clip with `segments` is captioned by the seconds it has played: a segment shows
from its `start` until the next one starts, but no longer than one second past its own `end`. A
segment without an `end` lasts until the next one starts, and one without a `speaker` takes the
clip's. An entry with neither `text` nor `segments` is ignored.

`allegiance` is optional, on a clip or a segment: `friend`, `enemy` or `neutral`, case ignored.
It colours the speaker's name blue, red or gold; a name without one, or with another word, keeps
the HUD's pale yellow, and the words stay white. A segment without an `allegiance` takes the
clip's only when it has no `speaker` of its own. A segment that repeats the clip's `speaker` does
not take the clip's `allegiance`; it needs its own.

Two voices are captioned, with the speaker's name first, each timed by its own playback position
so a caption ends with the voice. The mission radio covers the objective callouts, the VO dialogue
chains and the combat voice, which share the one radio queue; every pane shows the line on air near
its foot, the headset's HUD panel included. The briefing narration (`*_briefing.wav`, see
[briefing.md](briefing.md)) is captioned over the map on the briefing board, so REPLAY BRIEFING
restarts the captions with the voice. A campaign cinema's speech is inside the film and is not
captioned.

## The sound archives

`soundsh.zbd` and `soundsl.zbd` are [zbd-archive.md](zbd-archive.md) containers of whole `.wav`
files, stored raw. `CSVM/src/Mech3/Files/SoundZbd.cs` reads one in place: it opens the table and reads
each WAV on demand.

- **Contents.** `soundsh.zbd` holds 2,521 entries; `soundsl.zbd` holds the same names except
  `chaingun.wav`, 2,520 entries. The engine reads `soundsh` only.
- **Repeats.** Each archive has 44 entries whose name an earlier entry already has. Each is keyed by
  the [collision rule](zbd-archive.md#reader-rules-and-edge-cases) (`stem-N.wav`), today's zip entry
  name. In both archives every repeat holds the same bytes as its first occurrence, which a name
  the game asks for finds.
- **Lookup.** A sound is found by its key, case ignored, and when two keys differ only by case the
  first in table order wins. The one such pair, `VO_c4-RM-m3_Blacke_9.wav` and
  `VO_c4-RM-m3_blacke_9.wav`, holds the same 16,462 bytes in both archives (zip CRC32 `119681842`),
  so either answer is the same sound. Today's zip lookup (`SoundArchive`, a case-ignoring map
  filled in zip order) answers the later one of the pair. Every other name finds the same entry
  both ways.

## WAV format

All game WAVs (`soundsh.zbd` high-quality / `soundsl.zbd` low) are **MS ADPCM**
(fmt tag 2, 4-bit, 22050 Hz, mono or stereo). Godot only loads PCM/IMA-ADPCM/QOA, hence
the pure-C# decoder in `WavFile.cs`.

## Evidence & limits

This page states current format facts. Claim-specific evidence and limits remain beside the claims they support.
