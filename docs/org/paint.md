# The paint scheme, decoded from `crimson.exe`

Read out of the retail executable with Ghidra (static analysis of the shipped x86 build,
`crimson.exe`, `language x86:LE:32:default`), 2026-08-20, while opening `BL-394`'s livery half.
Every claim below names the function it came from.

Everything here is a description of *behaviour and layout*. No decompiler output is reproduced; the
addresses are given so any claim can be re-checked at source.

**What this page settles.** How a vehicle def's `paint_pattern`, `paint_decal1..3` and
`paint_color1..3` reach a spawned aircraft: the slots they parse into, the per-field rule that
decides between an authored def value and a per-instance override, and how three colour components
become one packed dword. It also covers how the retail `.BM` loader uses that scheme to tint,
overlay and expand a skin. The authored side (which key means what, the `.BM` byte layout, the
pattern census) is [`formats/paint.md`](../formats/paint.md); this page is the engine half.

⚠ **This page is a decode, not a proposal.** Where CSVM deliberately differs, that is listed at the
bottom rather than hidden.

## Function map

| Address | Role |
|---|---|
| `FUN_00479240` | The vehicle-def parser; reads the seven paint keys into the def struct |
| `FUN_0047c210` | Assembles a spawn's scheme record from the override record and the def |
| `FUN_0057a090` | The def's by-name property lookup, called once per key |
| `FUN_00414f40` | Copies the finished scheme into a dispatched message (`FUN_004084a0(8, …)`) |
| `FUN_004650d0` | Puts a registered scheme on one node's subtree, on textures made for that scheme |
| `FUN_004735b0` | The per-mission initialiser; paints CM19's two launch-hook props |
| `FUN_00401910` | Loads one `.BM`, applies its three tint masks and overlay, and expands the result |
| `FUN_00401e80` | The type-8 message handler; builds each skin's `.BM` path and calls the loader (`0x00401f1a`) |
| `0x0071db08` | The global default scheme, 17 dwords, copied wholesale on one branch |

## The def's paint slots

`FUN_00479240` looks each key up by name and writes a fixed slot. The parse is strictly positional:
no re-ordering, no indirection, no cross-slot logic.

| Key | String | Read at | Def slot |
|---|---|---|---|
| `paint_pattern` | `0x006281b0` | `0x0047b384` | `+0x220`, as a string object |
| `paint_decal1` | `0x006281c0` | `0x0047b3a9` | `+0x230` |
| `paint_decal2` | `0x006281d0` | `0x0047b3c7` | `+0x234` |
| `paint_decal3` | `0x006281e0` | `0x0047b3e5` | `+0x238` |
| `paint_color1` | `0x006281f0` | `0x0047b403` | `+0x23c`, `+0x240`, `+0x244` |
| `paint_color2` | `0x00628200` | `0x0047b439` | `+0x248`, `+0x24c`, `+0x250` |
| `paint_color3` | `0x00628210` | `0x0047b46f` | `+0x254`, `+0x258`, `+0x25c` |

A colour's three components come off the property's list elements at `+0xc`, `+0x14` and `+0x1c`
and go to three consecutive dwords in authored order. Every key's block is guarded by a
`TEST EAX, EAX; JZ` that skips the whole block, so a def authoring none of them leaves the slots as
the struct was initialised and inherits nothing by name.

## Assembling a spawn's scheme

`FUN_0047c210` (`0x0047de45`–`0x0047dfc5`) builds a 17-dword scheme record on the stack: the
airframe index, the pattern index, the three decals, then the three packed colours (the loader's
use of the first two is in "Compositing a skin"). Two paths reach it.

**The default-scheme path.** When the byte flag at `[EBP+0xb]` is set, the whole record is
`REP MOVSD`-copied from the global at `0x0071db08` (`0x0047de4c`) and the vehicle def is never
consulted at all.

**The override-over-def path.** Otherwise every field is taken from a per-instance override record
(fields `+0x124` through `+0x150`), falling back to the def's slot when the override is unset. The
fallback is decided **per field, not per colour**: each of the nine colour components tests
independently, so a scheme can inherit a def's red and green while overriding its blue.

The two sentinels are not the same, and treating them as one gets decals wrong:

- **Decals** count only values below `-1` as unset (`CMP ECX, -1; JL` at `0x0047de6c`, `0x0047de91`,
  `0x0047deb3`). `-1` is a legal override meaning "no decal in this slot".
- **Colour components** count any negative as unset (`TEST ECX, ECX; JGE` at `0x0047decf`,
  `0x0047dee8` and the six that follow).

So an aircraft whose override record leaves a field unset wears its **def's** authored value there.
That is the path an AI aircraft takes: its militia def's authored scheme is what it flies in unless
something explicitly sets a field, or the default-scheme branch is taken.

## Which pattern a spawn wears

The same function picks the pattern before it builds the record, and the pick decides which of the
two paths above runs, or whether any scheme is sent at all. Nothing in it reads the vehicle's team.

1. The pattern starts as the spawned vehicle's own def's `+0x220` string (`0x0047d95d`; the def
   pointer is the vehicle record's `+0x64`). A non-empty pattern string in the override record at
   `+0x120` replaces it (`0x0047da7f`). For a roster block that record is slots 68 to 80
   ([`formats/ai-rosters.md`](../formats/ai-rosters.md)), and every shipped campaign block leaves
   the pattern empty, the decals at `-2` and the colours at `-1`.
2. **An empty pattern sends no scheme at all** (`TEST EAX, EAX; JZ 0x0047dff9` at `0x0047db38`,
   skipping the dispatch). The aircraft keeps its shipped key skins. This is the Black Swan's
   Fury in CM16 to CM18: her block resolves `bswingman`, whose chain authors no paint key, and the
   Fury's shipped `fur_*` skins are her own black body with white bars. The `bsfury` def that
   authors `blckswan` is flown only as an enemy (C1C/M01).
3. `player_fortune` is renamed `fortune` and sets the default-scheme flag
   (`MOV byte ptr [EBP + 0xb], 0x1` at `0x0047dbef`), so the record is the global at `0x0071db08`
   and not the def's (empty) slots. Every def that authors it (`wingman`, `devastator`) therefore
   wears that one global scheme.
4. A pattern with no texture set (`0x0047dc4c`) or an airframe index of 11 (`0x0047dc6c`) also
   sends nothing. Any other airframe is checked against a per-airframe list of legal patterns
   (the switch after `0x0047dc6c`, `blckswan` among the Fury's at `0x0047dd65`), and a mismatch
   only prints `Warning: invalid combination of airframe and pattern` (`0x0047de1f`); the scheme
   is still sent.

## The two props a mission paints

`FUN_004735b0` paints two scenery nodes, in one mission. The block at `0x00475678` compares the
chapter with `c4` and then the mission with `m04`, and either mismatch jumps past it to
`0x0047577f`. It builds one scheme record: the `blackhat` pattern (`0x004756bd`), decal 21 in the
first slot (`0x004756cd`), decal 2 in the other two (`0x004756d5`, `0x004756d9`), and the colours
(177,130,66), (119,74,43) and (66,39,15) (`0x004756dd` to `0x004756ed`). `anim2_brigand` takes it as
airframe 4 (`0x0047570b`) and `anim2_autogyro` as airframe 0 (`0x00475754`), the two aeroplanes a
launch hook shows before the roster aircraft replaces it
([`enemy-generators.md`](../formats/mission-entities/enemy-generators.md)). `FUN_00414f40` registers
the scheme under the node's name and `FUN_004650d0` puts it on that node. `bhatbrigand` and
`bhatgyro`, the defs of the aircraft that take over, author the same seven values.

`FUN_004650d0` has three callers: these two (`0x00475732`, `0x00475777`) and the vehicle spawn
(`0x0047e035`). The hooks' two Warhawks, `anim_warhawk` and `anim2_warhawk`, are never painted. Their
chapter skins already show the Black Hats' livery.

## Packing a colour

Each colour's three components are packed into one dword (`0x0047df0c`–`0x0047df1b`, and the two
repetitions that follow):

    packed = (third << 16) | (second << 8) | first

The first authored component ends up in the low byte. Each component is masked to `0xff` on the way
in, so an out-of-range authored value wraps rather than clamping.

`FUN_00401910` reads tint bytes 0, 1 and 2 as red, green and blue. The first authored component in
the low byte therefore reaches red, the second reaches green, and the third reaches blue.

## Compositing a skin

The scheme record is handed to `FUN_00414f40` (`0x0047dff1`), which copies its first eight dwords
into a message and passes it to `FUN_004084a0` with type 8. Record dwords 0 and 1 land at message
`+0x2c` and `+0x40`, and the three packed colours (dwords 5, 6 and 7, stored at `0x0047df25`,
`0x0047df79` and `0x0047dfc5`) land at `+0x68`, `+0x6c` and `+0x70`. The dispatcher's case 8 calls
`FUN_00401e80` with the message directly. That function builds
`assets\graphics\<pattern>\<skin>.bm` from the 14-entry pattern-folder table indexed by `+0x40` and
the per-aircraft skin-name table indexed by `+0x2c`, and calls `FUN_00401910` (`0x00401f1a`, its
only call site) once per skin with `+0x68` as the tint pointer. Nothing on the way permutes the
colours, so tint 1, 2 and 3 are `paint_color1..3`.

The file layout is in [`formats/rof.md`](../formats/rof.md#bitmap-textures). For each output
channel, the loader starts `v` at the corresponding shading-map byte and applies mask slots 1, 2
and 3 in file order. For mask amount `m` and the matching tint channel `c`, both in 0..255:

```text
round255(x) = (257*x + 32768) >> 16
tinted = round255(m*v*c)
v = round255(tinted + (255-m)*v)
```

The formula shown for `round255` is the loader's exact integer operation. The name is shorthand:
the operation approximates rounded division by 255 over these products and can differ from it by
at most 1. A zero mask leaves `v` unchanged; a full mask scales it by the tint channel.
Intermediate values blend the tinted channel into the current value, so slot order remains
significant even when the three mask amounts total 255. The mask loop runs from `0x00401b7a` to
`0x00401c50`.

The overlay follows the masks. Its bytes 0, 1 and 2 are red, green and blue; byte 3 is blend amount
`a`. For overlay channel `o`:

```text
v = round255(a*o + (255-a)*v)
```

The overlay loop is at `0x00401d5f` to `0x00401de7`. The surface conversion at `0x005d201a`
packs working bytes 2, 1 and 0 into the high, middle and low colour fields. It does not copy byte 3
to the returned texture's alpha channel.

The loader expands the composed `width` by `height` image to a square whose side is
`max(width, height)`. The two integer divisions at `0x00401969` and `0x00401986` derive the axis
expansion factors; shorter axes repeat pixels with nearest-neighbour sampling. The evidenced files
exercise 1:1 and 2:1 ratios, so non-integral ratios remain unestablished. Output row zero still
comes from source row `height - 1`.

These addresses are absolute virtual addresses in the project's `crimson.exe`, SHA-256
`530F29B4A5B293B482A66895D76E3108073DBAA62851228EBB69783EA45E6081`. An instruction-emulation
check covers 99 invented records, run on a CSFix-patched executable whose code at every cited
address is identical to this one's, and the decoder output is also checked over the six
`FORTUNE/FIR_*.BM` files with invented tints. This evidence does not establish that every `.BM` is
selected at runtime.

## Where CSVM differs

- `PlanePainter` applies the loader's mask and overlay arithmetic but keeps the source rectangle
  instead of expanding it to a square.
- CSVM has no per-instance override record. A player scheme comes from the launch menu or `--paint=`
  and an AI scheme from the def or the livery picker, so the per-field fallback above has no
  equivalent yet; it becomes relevant only when a mission or a saved plane can override one
  component of an otherwise authored scheme.
- CSVM paints a campaign block off its AI def, the militia variant `PlaneStats` flies. Where the
  block's own def is no variant of its airframe (`bswingman` on the Fury) the livery is read off
  that own def instead (`RosterSpawnPlan.LiveryDef`), and one authoring nothing flies the shipped
  skins on either team, as step 2 above does. A profile wingman flying a `w<plane>` twin, and every
  enemy, still follow the routing in `AiFlightAssembler.MilitiaScheme` rather than this page's
  team-blind rule.
- CSVM reads the scheme of CM19's two hook props off `bhatbrigand` and `bhatgyro` rather than a
  literal, and paints them as the world is built (`WorldSession.LaunchHookPaint`).
- CSVM keeps colours as an RGB triple rather than one packed dword, so the packing formula is a
  decode of the original's storage, not a shape to reproduce.
