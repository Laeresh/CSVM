"""The generated islands' ground recipe for ground_textures.py: grass (the sand role), jungle floor (the scrub
role), volcanic rock, paving and the shore's beach, and the edge overlays that fade jungle, rock and beach onto
their neighbours. Nothing here is drawn from the game's pixels: each texture is tileable noise shaped for its
ground, mapped onto a five-colour palette whose colours and shares were read off the C3 texture the kind
replaces (k-means, k=5), as the desert's were off C2's.

Run it to write the islands' pictures: python island_ground.py [--sheet <path>]. The file names are
islands_profile.json's `grounds`; ground_textures.py says what a recipe provides.
"""

import os
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ground_textures  # noqa: E402
import plains_ground  # noqa: E402
from ground_textures import band, paint, relief  # noqa: E402

BIOME = "islands"
SEED = 31

# TUNE. Each ground's normal map, as the RMS slope of its relief at 1024 px: grass soft, the jungle's crowns
# standing off it, rock rough and cracked.
RELIEF = {"sand": 0.2, "scrub": 0.5, "rock": 0.5, "paved": 0.08, "beach": 0.15}

# (sRGB colour, share of the texture) darkest first, each from the C3 texture the kind replaces or stands for:
# grass from cliff1 (the sand role's), jungle from forest1 (the scrub role's), rock from rockbase, the beach
# from sand128, paving from gravelroad, C3's packed road.
PALETTES = {
    "sand": [((0.068, 0.129, 0.041), 0.089), ((0.144, 0.213, 0.114), 0.236), ((0.205, 0.279, 0.166), 0.297),
             ((0.284, 0.339, 0.221), 0.256), ((0.395, 0.427, 0.289), 0.122)],
    "scrub": [((0.083, 0.140, 0.048), 0.134), ((0.150, 0.222, 0.111), 0.288), ((0.213, 0.293, 0.158), 0.310),
              ((0.296, 0.379, 0.215), 0.205), ((0.442, 0.519, 0.313), 0.063)],
    "rock": [((0.167, 0.212, 0.179), 0.051), ((0.222, 0.266, 0.239), 0.094), ((0.276, 0.318, 0.283), 0.287),
             ((0.330, 0.369, 0.337), 0.377), ((0.407, 0.430, 0.411), 0.191)],
    "paved": [((0.458, 0.367, 0.259), 0.049), ((0.482, 0.391, 0.290), 0.105), ((0.518, 0.411, 0.293), 0.236),
              ((0.547, 0.435, 0.321), 0.374), ((0.600, 0.479, 0.346), 0.236)],
    "beach": [((0.902, 0.788, 0.602), 0.124), ((0.902, 0.803, 0.647), 0.122), ((0.902, 0.810, 0.679), 0.041),
              ((0.937, 0.813, 0.644), 0.172), ((0.939, 0.832, 0.694), 0.540)],
}

# The desert's edge overlays. TUNE.
EDGE = {"from": 0.55, "ramp": 3.0, "patches": ((0.45, 20), (0.15, 6))}


def grass(rng):
    # Broad pale and dark sweeps of meadow, a fine blade grain, and the darkest share as scattered tussocks.
    sweep = band(rng, 80) + 0.5 * band(rng, 24)
    grain = band(rng, 2, 0.7)
    tuft = np.maximum(band(rng, 6, 0.6), 0) ** 2
    field = sweep + 0.4 * grain - 1.0 * tuft
    return relief(paint(field, PALETTES["sand"]), field, 0.02), 0.5 * sweep + grain + 2.0 * tuft


def jungle(rng):
    # Crowns: round blobs about 10 px across over a clumping field, lit on top, with dark gaps between them.
    clump = band(rng, 40)
    crown = band(rng, 10, 0.45) + 0.5 * band(rng, 4, 0.6) + 0.6 * clump
    field = crown + 0.15 * band(rng, 0.75, 0.7)
    return relief(paint(field, PALETTES["scrub"]), crown, 0.05), crown


def rock(rng):
    # As the desert's: isotropic blotches cut by ridged cracks, so a face stretched down its slope shows no grain.
    blotch = band(rng, 40) + 0.6 * band(rng, 12) + 0.25 * band(rng, 3, 0.7) + 0.12 * band(rng, 0.75, 0.7)
    cracks = 1 - np.abs(band(rng, 24, 0.4))
    groove = np.clip(cracks - 0.75, 0, None) * 4
    field = blotch - 1.4 * groove
    return relief(paint(field, PALETTES["rock"]), blotch, 0.05), blotch - groove


def paved(rng):
    # Packed gravel: broad faint stains and a coarse grit, isotropic, since the world maps it unturned.
    stain = band(rng, 64) + 0.5 * band(rng, 16)
    grit = band(rng, 1.5, 0.7)
    field = stain + 0.8 * grit
    return relief(paint(field, PALETTES["paved"]), grit, 0.015), grit + 0.3 * stain


def beach(rng):
    # As the desert's: broad, faint drifts under a fine grain of ripples.
    drift = band(rng, 96) + 0.5 * band(rng, 24)
    ripple = band(rng, 2, 0.6)
    field = drift + 0.4 * ripple
    return relief(paint(field, PALETTES["beach"]), field, 0.015), 0.3 * drift + ripple


GROUNDS = {"sand": grass, "scrub": jungle, "rock": rock, "paved": paved, "beach": beach}
GROUPS = (("sand", "scrub", "rock", "paved", "beach"),)
# The Plains' dirt track in red-brown earth, for a harbour's road. TUNE.
TRACK = {"crown": (0.400, 0.345, 0.205), "rut": (0.480, 0.340, 0.235), "dust": (0.640, 0.480, 0.345), "verge": (0.300, 0.300, 0.165)}
OVERLAYS = {"island_track": lambda rng: plains_ground.track(rng, TRACK)}

if __name__ == "__main__":
    ground_textures.main(sys.modules[__name__], sys.argv[1:])
