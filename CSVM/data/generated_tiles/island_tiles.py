"""The generated islands' landforms, the landform module tile_core writes islands.json from:
python island_tiles.py. tile_core's docstring holds the tile format and what a landform module provides.

The set holds low island ground alone: one corner class, the coastal plain (L), whose edges carry the plain
seam "LL" at PLAIN metres. Its tiles are the plain under the gentle relief, a few variants so the 1 km
lattice does not repeat one tile; the game's hill field (islands_profile.json's hills) raises the hills.
The ground is grass (the sand role) on the plain, jungle floor (the scrub role) where the relief rises
past JUNGLE_ABOVE in a second relief field, and rock past the profile's rock_slope. That field is shared across
each seam as the heights' is, so the jungle's patches run on across the tile edges.

The beaches, sea corners (S) and shores, the base and the airfield a strike pins, cliffs, peaks, reefs
and jungle valleys come later (PLAN-generated-biomes B8 to B12): a corner class is a letter in CLASSES,
the crossings an edge between two may carry go in seam_names, their heights in seam_profile, and each
new tile kind is appended to jobs(), so the older tiles keep their seeds.
"""

import sys
from functools import partial

import numpy as np

sys.dont_write_bytecode = True
# After the flag, so no __pycache__ lands beside the tiles.
from tile_core import (N, ROCK, SAND, SCRUB, SPACING, WATER, load_profile, outer_edges, patterns,  # noqa: E402
                       relief, settle, write)

# This module is the landform tile_core reads.
LAND = sys.modules[__name__]
BIOME = "islands"
PROFILE = load_profile(BIOME)

# The coastal plain's height, metres. TUNE: between C3's land p25 (54 m) and p50 (121 m), and 40 m over
# the profile's beach_top, so a world with no sea grows no beach inland.
PLAIN = 60.0
# The corner classes and the plain height each holds.
CLASSES = {"L": PLAIN}

# The gentle relief, as the desert's. TUNE.
RELIEF_HEIGHT = 12.0
RELIEF_WAVE = 400.0
EROSION_PASSES = 6
TALUS_SLOPE = 1.6
EROSION_RATE = 0.25

# The rock rule, the profile's rock_slope, which the game's hills tip ground past too.
CLIFF_SLOPE = PROFILE["rock_slope"]
# Jungle floor where a relief field of its own (tile_core.relief) passes this, metres: about two quads in five, the
# field's median being near -2 m. The heights cannot key it: erosion lowers a tile's middle against its pinned edges,
# which then went all jungle. TUNE.
JUNGLE_ABOVE = -1.5

# Plain tiles, each drawn from its own seed: enough that neighbouring cells rarely repeat one. TUNE.
PLAIN_VARIANTS = 4

BASE_SEAM = "LL"
# No class is high ground yet, so every edge has a port; paths keep under 50 m over the plain.
PATH_HIGH = ""
PATH_LOW = PLAIN + 50.0
PATH_FLOOR = PLAIN

OBJECTS = {}
PAINT = {}


def seam_names(a, b):
    """Every seam an edge from corner a to corner b may carry: the plain seam between two plain corners."""
    return [a + b]


def seam_profile(label, s):
    """Height and wash along an edge named `label`: its corners' plain, flat."""
    return np.full_like(s, CLASSES[label[0]]), np.zeros_like(s)


def ground(h, patch):
    out = []
    for b in range((h.shape[0] - 1) // 2):
        for a in range((h.shape[1] - 1) // 2):
            q = h[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2]
            slope = (q.max() - q.min()) / (2 * SPACING)
            out.append(WATER if q.max() < 0 else ROCK if slope > CLIFF_SLOPE
                       else SCRUB if patch[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2].mean() > JUNGLE_ABOVE else SAND)
    return "".join(out)


def plain(edges, seed):
    """A one-cell plain tile: the plain pinned to its seams under the shared relief."""
    rng = np.random.default_rng(seed)
    idx = np.arange(N + 1) * SPACING
    x, z = np.meshgrid(idx, idx)
    outer = outer_edges([(0, 0)], edges)
    h, _ = settle(LAND, rng, np.full_like(x, PLAIN), np.zeros_like(x), outer, x, z)
    return h, ground(h, relief(LAND, rng, outer, x, z))


def jobs():
    """The islands' tiles in seed order; a kind added goes last, so every older tile keeps its seed."""
    out = []
    for edges in patterns(LAND, [["L"] * 4]):
        for v in range(PLAIN_VARIANTS):
            out.append(("-".join(edges) + f"-plain{v + 1}", None, edges, 1.0, partial(plain, edges)))
    return out


if __name__ == "__main__":
    write(LAND)
