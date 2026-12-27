"""The generated desert's ground recipe for ground_textures.py: sand, scrub, rock, the airfield's
paving and the shore's beach, and the edge overlays that fade scrub, rock and beach onto their
neighbours. Nothing here is drawn from the game's pixels: each texture is tileable noise shaped for
its ground, mapped onto a five-colour palette whose colours and shares were read off C2's terpat04,
terpat01 and cliff01 (k-means, k=5), the way the vegetation generators take their colours from the
cards. Each ground also gets a <name>_normal map from the height-like field its picture was painted
from.

Run it to write the desert's pictures: python desert_ground.py [--sheet <path>]. The file names are
desert_profile.json's `grounds`; ground_textures.py says what a recipe provides. desert_map.py (in
../generated_tiles) loads this file for PALETTES, so the writing stays behind __main__.
"""

import os
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ground_textures  # noqa: E402
import plains_ground  # noqa: E402
from ground_textures import band, paint, relief  # noqa: E402

BIOME = "desert"
SEED = 7

# TUNE. Each ground's normal map, as the RMS slope of its relief at 1024 px: sand rippled, scrub
# bushes standing off it, rock rough and cracked. The shader's strength scales all three.
RELIEF = {"sand": 0.25, "scrub": 0.4, "rock": 0.5, "paved": 0.08, "beach": 0.15}

# (sRGB colour, share of the texture) darkest first, from C2's own textures.
PALETTES = {
    "sand": [((0.414, 0.415, 0.268), 0.173), ((0.503, 0.481, 0.321), 0.187), ((0.592, 0.526, 0.389), 0.180),
             ((0.653, 0.559, 0.424), 0.282), ((0.704, 0.597, 0.453), 0.177)],
    "scrub": [((0.274, 0.297, 0.220), 0.116), ((0.424, 0.429, 0.281), 0.260), ((0.565, 0.511, 0.334), 0.267),
              ((0.715, 0.602, 0.415), 0.207), ((0.914, 0.743, 0.518), 0.151)],
    "rock": [((0.295, 0.288, 0.214), 0.072), ((0.389, 0.378, 0.302), 0.188), ((0.457, 0.447, 0.371), 0.269),
             ((0.523, 0.515, 0.441), 0.319), ((0.614, 0.606, 0.536), 0.151)],
}
# The airfield's oiled, rolled surface: not read off C2, which paints no runway. Rock's greys at
# PAVED_SHADE, so it reads darker than the sand round it. TUNE.
PAVED_SHADE = 0.62
PALETTES["paved"] = [(tuple(PAVED_SHADE * c for c in colour), share) for colour, share in PALETTES["rock"]]
# The beach's washed sand: sand's three palest colours lifted BEACH_LIFT toward white, so it reads pale
# against the desert, with none of its olive. Not read off C2's beach1, a strip that paints its sand and
# its water in one. TUNE.
BEACH_LIFT = 0.3
PALETTES["beach"] = [(tuple(c + BEACH_LIFT * (1 - c) for c in colour), share) for colour, share in PALETTES["sand"][2:]]

# The edge overlays: clear down to 55 % of the strip, then opaque a third of the strip further down,
# the line broken by patches of 20 and 6 m wavelength (a pixel is a metre at 256 px).
EDGE = {"from": 0.55, "ramp": 3.0, "patches": ((0.45, 20), (0.15, 6))}


def sand(rng):
    # Broad pale and dark drifts, a fine grain, and the darkest share as sparse olive speckles.
    drift = band(rng, 96) + 0.5 * band(rng, 32)
    grain = band(rng, 3, 0.7)
    speck = np.maximum(band(rng, 5, 0.6), 0) ** 2
    field = drift + 0.35 * grain - 1.2 * speck + 0.2 * band(rng, 0.75, 0.7)
    # The relief map raises the speckles as tufts, where the picture darkens them.
    return relief(paint(field, PALETTES["sand"]), field, 0.02), field + 2.4 * speck


def scrub(rng):
    # Bushes in clumps: a mid-scale clumping times a small blob scale, the darkest shares, with the
    # pale sand between them; each bush shaded so it stands off the ground.
    clump = band(rng, 48)
    bush = np.maximum(band(rng, 7, 0.5) + 0.8 * clump, 0)
    ground = band(rng, 64) + 0.3 * band(rng, 3, 0.7)
    field = 0.6 * ground - 1.6 * bush + 0.15 * band(rng, 0.75, 0.7)
    return relief(paint(field, PALETTES["scrub"]), -bush, 0.04), bush + 0.3 * ground


def rock(rng):
    # Isotropic blotches cut by ridged cracks, so a face stretched down its slope shows no grain.
    blotch = band(rng, 40) + 0.6 * band(rng, 12) + 0.25 * band(rng, 3, 0.7) + 0.12 * band(rng, 0.75, 0.7)
    cracks = 1 - np.abs(band(rng, 24, 0.4))
    field = blotch - 1.4 * np.clip(cracks - 0.75, 0, None) * 4
    groove = np.clip(cracks - 0.75, 0, None) * 4
    # The relief map cuts the cracks in as grooves; the baked shade keeps the blotches alone.
    return relief(paint(field, PALETTES["rock"]), blotch, 0.05), blotch - groove


def paved(rng):
    # Broad, faint oil stains and a fine grit, isotropic, since the world maps it unturned under a turned runway.
    stain = band(rng, 64) + 0.5 * band(rng, 16)
    grit = band(rng, 1.5, 0.7)
    field = stain + 0.6 * grit
    return relief(paint(field, PALETTES["paved"]), grit, 0.01), grit + 0.3 * stain


def beach(rng):
    # Broad, faint drifts under a fine grain of wind ripples; no speckle, since nothing grows on it.
    drift = band(rng, 96) + 0.5 * band(rng, 24)
    ripple = band(rng, 2, 0.6)
    field = drift + 0.4 * ripple
    return relief(paint(field, PALETTES["beach"]), field, 0.015), 0.3 * drift + ripple


GROUNDS = {"sand": sand, "scrub": scrub, "rock": rock, "paved": paved, "beach": beach}
# Paving, then the beach, came after the first three and draw from generators of their own, so the
# older grounds kept their bytes.
GROUPS = (("sand", "scrub", "rock"), ("paved",), ("beach",))
# The Plains' dirt track in pale dust, for a harbour's road. TUNE.
TRACK = {"crown": (0.600, 0.530, 0.385), "rut": (0.520, 0.435, 0.315), "dust": (0.770, 0.675, 0.520), "verge": (0.560, 0.485, 0.340)}
OVERLAYS = {"desert_track": lambda rng: plains_ground.track(rng, TRACK)}

if __name__ == "__main__":
    ground_textures.main(sys.modules[__name__], sys.argv[1:])
