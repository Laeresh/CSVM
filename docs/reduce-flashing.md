# Reduce Flashing: what the option softens and why

What the Reduce Flashing option does to each flash the game draws, why its numbers are what they are,
what it leaves alone, and what that comes to when measured. The option is an aid for photosensitive
players and the original has nothing like it. GAME OPTIONS holds its row, and a warning on the first start
offers it. The rule is `CSVM/src/Utils/ReduceFlashingSetting.cs`, routed from
[`architecture.md`](architecture.md) into [`architecture/Utils.md`](architecture/Utils.md). With the
option off nothing here applies and every flash is drawn as authored.

## Contents

- [The rule](#the-rule)
- [Why a third](#why-a-third)
- [What is covered](#what-is-covered)
- [What is not covered](#what-is-not-covered)
- [What it comes to](#what-it-comes-to)

## The rule

**A light that flashes swells once over its own length.** At `t` seconds into a flash of `T` seconds it is
drawn at `Swell` times what it would have been, and `Swell` is `1/3 * sin^2(pi t / T)`. It rises from
nothing, stands at a third in the middle and is back at nothing at the end, so there is no edge.

**A flash under 0.3 s peaks lower in proportion**, so none rises faster than one of 0.3 s. That one's
largest change in one step, at 60 steps a second, is 0.058 of the light as authored. Two such flashes can
overlap, as an AP burst's two lights do, and together they stay under a twelfth, the most the suites allow.
At 0.25 s the AP burst would stand at that limit.

**A light is a flash when its own sequence switches it on and off again** (`LightChannel.FlashLength`). A
light that loops or stays on is a fire's or a beacon's and is drawn as authored. The data can cut a swell
short in three ways, all in
[`org/ordnanceTypes.md`](org/ordnanceTypes.md#how-long-an-authored-burst-light-burns), and each has its rule:

- ⚠ Read the length by [the event clocks](org/sequences.md#three-clocks-and-which-origin-reads-which), never
  as the sum of the run times. A length that is too long ends the swell before it has fallen.
- ⚠ A swell that has begun runs out, even if the node the light hangs on is hidden meanwhile. An AP rocket's
  light therefore stands 0.4 s under the option, without the dark tenth of a second it has as authored.
- ⚠ The widest range the light has reached is the one drawn, since a flash rocket's authored range falls
  through zero before the light goes out.

**A burst's screen wash becomes one swell in one colour.** An HE, AP or flak burst authors a chain of
`FBFX_COLOR_FROM_TO` steps that trades white for a second colour and back: violet, yellow-green or black.
Under the option the whole chain is one swell in its opening colour, which is white in all three, at the
strongest opacity it authors.

**A hit's wash keeps its opacity and its time and loses its brightness.** A flash or sonic rocket's wash
hides the picture as fully and for as long, so the pilot is blinded as long. Its brightest channel is held
to a third (`Dim`), so white becomes dark grey, and its release runs to nothing where the original's is cut
at 37 per cent. The envelope that hides the target marker is untouched.

**The sun's wash creeps.** It takes two seconds to its full opacity and as long back
(`LensFlareRig.WashStep`), where it is drawn at once when the sun comes into view. After a cutscene, which
hides it, it starts again from nothing.

## Why a third

[WCAG 2.3.1](https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html) counts a
flash as a pair of opposing changes in relative luminance of a tenth or more of the full range, where the
darker picture is below 0.80, and allows three of them in any second. The strongest burst wash is a flak
burst's, white at half opacity. At a third of that it moves the luminance of any grey picture by at most
0.084, so it is no flash by that measure. The sun's wash at two seconds changes any picture by less than
a third in a second, and three flashes take a travel of 0.6.

A light has no such figure of its own, because what it does to the picture depends on the ground it falls
on, so it takes the same third and is measured in rendered frames below. The option lowers the risk. It is
no claim that the game conforms to WCAG.

## What is covered

| Flash | Where | Under the option |
|---|---|---|
| Muzzle flash, rounds in flight, gun hits | `Flight/Weapons/Projectile.cs`, `Mech3/Anim/LightChannel.cs` | no light |
| Storm lightning | `Effects/Lightning.cs` | single flashes at half the rate, at least 2 s apart |
| Explosion lights as authored: every rocket, torpedo and flak burst, and every building, tank, boat or vehicle whose explosion authors one | `Mech3/Anim/LightChannel.cs` | one swell |
| Enhanced Graphics' burst lights, with their flicker | `Mech3/WorldLights.cs` | one swell |
| The screen wash of an HE, AP or flak burst within 100 m | `Mech3/Anim/AnimRuntime.cs`, `UI/Boards/ScreenFlash.cs` | one swell in white |
| The wash of a flash or sonic hit | `UI/Boards/ScreenFlash.cs`, `UI/Boards/BlendWash.cs` | a third as bright, no cut at the end |
| The smoke screen's wash | the same | its dark green stays, no cut at the end |
| The sun's white wash | `Session/World/LensFlareRig.cs`, `Session/World/WorldFlareRig.cs` | two seconds in, two out |
| The three glows of C1's hotel sign and the sparks of C1B's lighthouse, whose sequences switch them off | `Mech3/Anim/LightChannel.cs` | one swell each time |

## What is not covered

- The original's films, which play unchanged, and a cutscene's own fades.
- The pictures of muzzle flashes, tracers, gun hits and fireballs. They are sprites and not lights. Enhanced's own
  muzzle flash is larger and brighter than the data's, so the option draws that one at a third.
- The flicker of fires.
- Police, beacon, dock and wing lights.
- The sun's disc and its rings, which come and go at once and are small.
- The HUD's blinking lamps, the damage dial and the order pad's label.
- Two bursts at once. Each swells by itself, and their washes and lights add up.
- The start of a cutscene, which takes the sun's wash away in one frame, 0.66 of white at most.
- **A flash or sonic hit on a bright picture.** The wash is dark under the option and still hides the
  picture, so a white sky falls from a luminance of 1.0 to 0.09 (flash) or 0.02 (sonic) and comes back. That
  is far more than a tenth, so by WCAG's measure such a hit is a flash. At full strength it falls over
  0.75 s and comes back over 1.75 s.

## What it comes to

Measured by the suite `reduce-flashing-bursts` at 60 steps a second. "Step" is the largest change from one
step to the next.

| | Off: peak | Off: step | On: peak | On: step |
|---|---|---|---|---|
| HE burst's lights, Original | 1.95 | 1.95 | 0.60 | 0.067 |
| HE burst's light, Enhanced | 4.63 | 4.63 | 0.23 | 0.016 |
| AP burst's lights | 1.00 | 1.00 | 0.33 | 0.072 |
| Flak burst's light | 0.95 | 0.95 | 0.32 | 0.041 |
| Torpedo's light, Original | 1.00 | 1.00 | 0.33 | 0.022 |
| Flash rocket's light, Enhanced | 15.9 | 15.9 | 0.57 | 0.047 |
| HE wash, change of any grey picture's luminance | 0.35 | 0.35 | 0.049 | 0.002 |
| AP wash, the same | 0.21 | 0.21 | 0.067 | 0.003 |
| Flak wash, the same | 0.68 | 0.68 | 0.084 | 0.004 |

A flash rocket's wash does not add light to a picture but replaces it. A mid-grey picture (luminance 0.21)
rises to 1.00 with the option off, by 0.21 in one step. With it on it falls to 0.09, by at most 0.003 in one
step.

`reduce-flashing-every-light` plays all 81 lights that a definition of any chapter or mission switches on
and off again. With the option on each is lit once for each time it is switched on, and the largest step of
any is 0.058 of the light as authored.

In rendered frames the change is measured over the whole picture. The weapon lab fires one rocket a second
at C1's bridge from 60 m, and 130 frames in a row are captured. One run for each cell of the table, with
`wep_05` (AP) or `wep_06` (HE), `original` or `enhanced`, and `off` or `on`:

```powershell
.\scripts\RunProbe.ps1 -Resolution 640x360 -TimeoutSec 280 --chapter=C1 --weapon-lab=wep_05 --weapon-fire `
    --weapon-surface=buildings --weapon-standoff=60 --graphics=original --reduce-flashing=off `
    --frames=60 --shots=130 "--screenshot=<folder>\ap.png"
```

The figure is the largest change of the picture's mean relative luminance (WCAG's) from one frame to the
next, read with Pillow:

```python
import glob, re, sys
from PIL import Image

def luminance(path):
    px = list(Image.open(path).convert("RGB").resize((64, 36), Image.BOX).getdata())
    lin = lambda v: v / 255 / 12.92 if v / 255 <= 0.04045 else ((v / 255 + 0.055) / 1.055) ** 2.4
    return sum(0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b) for r, g, b in px) / len(px)

frames = sorted(glob.glob(sys.argv[1]), key=lambda p: int(re.findall(r"\d+", p)[-1]))
values = [luminance(p) for p in frames]
print(max(abs(b - a) for a, b in zip(values, values[1:])))
```

| | Off | On |
|---|---|---|
| AP rockets, Original | 0.099 | 0.007 |
| AP rockets, Enhanced | 0.097 | 0.006 |
| HE rockets, Original | 0.071 | 0.006 |
| HE rockets, Enhanced | 0.154 | 0.005 |
