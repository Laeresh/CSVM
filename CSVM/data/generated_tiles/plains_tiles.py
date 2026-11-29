"""The generated Plains' landforms, the landform module tile_core writes plains.json from: python plains_tiles.py.
tile_core's docstring holds the tile format and what a landform module provides.

The land is one corner class, the plain (P), whose edges carry one of the plain seams (PLAIN_SEAMS) at PLAIN metres
under a faint relief. The seams differ in the relief they carry, so the 1 km lattice does not repeat one edge. The
ground is prairie (the sand role) everywhere; the profile's rock rule (rock_slope, breaks earth) finds no quad this
flat. Every Plains landform is a world-space field in the game (plains_profile.json, PLAN-plains-biome B3): the swell,
the dry draws (the channels group), the breaks and the butte. So the tiles carry no corner class or seam for them, and
the guaranteed-solve set stays the plain's. The Plains lay no sea, so no tile holds a sea corner.

The set pieces are tile_core's on the plain, their PP seams on every outer edge, so each adds a tile and no seam: the
airfield a strike pins, and the flat base (base-flat) a world lays after its fill as its large base pad. Each new tile
kind is appended to jobs(), so the older tiles keep their seeds.
"""

import os
import sys
from functools import partial

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
# After the flag, so no __pycache__ lands beside the tiles.
from tile_core import (AIRFIELD_CELLS, AIRFIELD_OBJECTS, AIRFIELD_PAINT, AIRFIELD_PAVED, BASE_CELLS, BASE_OBJECTS, N,  # noqa: E402
                       PAVED, QUADS, ROCK, SAND, SPACING, airfield_pad, base_pad, load_profile, outer_edges, patterns,
                       settle, write)

# This module is the landform tile_core reads.
LAND = sys.modules[__name__]
BIOME = "plains"
PROFILE = load_profile(BIOME)

# The plain's height, metres: deep enough that the breaks' deepest cut (80 m), the swell's trough and a dry draw stay well
# over the profile's beach_top, so no beach is laid inland. TUNE.
PLAIN = 200.0
CLASSES = {"P": PLAIN}

# A faint relief under the swell: the plains' relief within 512 m is 6 m at p50 (A1). TUNE.
RELIEF_HEIGHT = 5.0
# 500 m, not the islands' 400: tile_core.relief's lattice shift outruns value_noise's slack at a 100 m octave over a 3 km set piece.
RELIEF_WAVE = 500.0
EROSION_PASSES = 6
TALUS_SLOPE = 1.6
EROSION_RATE = 0.25

# The rock rule, the profile's rock_slope, which the breaks' walls and the butte's flanks pass in the game.
CLIFF_SLOPE = PROFILE["rock_slope"]

# The all-PP plain tile's variants, each drawn from its own seed, and the seams an edge between two plains may carry.
# As the islands' plain (island_tiles.py): three seams take 24 patterns. TUNE.
PLAIN_VARIANTS = 4
PLAIN_SEAMS = ["PP", "PPa", "PPb"]

BASE_SEAM = "PP"
# No class is high ground, so every edge has a port; paths keep under 50 m over the plain.
PATH_HIGH = ""
PATH_LOW = PLAIN + 50.0
PATH_FLOOR = PLAIN

# The set pieces' buildings and paint are tile_core's; C2 is the Plains' borrowed chapter, so they name no chapter of their own.
OBJECTS = {"airfield": AIRFIELD_OBJECTS, "base-flat": BASE_OBJECTS}
PAINT = {"airfield": AIRFIELD_PAINT}


def seam_names(a, b):
    """Every seam an edge from corner a to corner b may carry: each of PLAIN_SEAMS between two plains."""
    assert a == b == "P", (a, b)
    return PLAIN_SEAMS


def seam_profile(label, s):
    """Height and wash along an edge named `label`: flat at the plain."""
    return np.full_like(s, PLAIN), np.zeros_like(s)


def ground(h):
    out = []
    for b in range((h.shape[0] - 1) // 2):
        for a in range((h.shape[1] - 1) // 2):
            q = h[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2]
            out.append(ROCK if (q.max() - q.min()) / (2 * SPACING) > CLIFF_SLOPE else SAND)
    return "".join(out)


def plain(edges, seed):
    """A one-cell plain tile: the plain pinned to its seams under the shared relief."""
    rng = np.random.default_rng(seed)
    idx = np.arange(N + 1) * SPACING
    x, z = np.meshgrid(idx, idx)
    h, _ = settle(LAND, rng, np.full_like(x, PLAIN), np.zeros_like(x), outer_edges([(0, 0)], edges), x, z)
    return h, ground(h)


def set_piece(cells, pad_at, paved, seed):
    """A set piece on the plain: its level pad (pad_at) at PLAIN easing into the relief before every edge, and its `paved`
    quads paved."""
    rng = np.random.default_rng(seed)
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
    x, z = np.meshgrid(np.arange(cols * N + 1) * SPACING, np.arange(rows * N + 1) * SPACING)
    outer = outer_edges(cells, [BASE_SEAM] * (2 * (cols + rows)))
    pad = pad_at(rng, x, z)
    # The relief must reach the box's edges whole, or a seam would not meet its neighbour.
    assert pad[0].max() == pad[-1].max() == pad[:, 0].max() == pad[:, -1].max() == 0
    h, _ = settle(LAND, rng, np.full_like(x, PLAIN), np.zeros_like(x), outer, x, z, 1 - pad)
    out = list(ground(h))
    for a0, b0, a1, b1 in paved:
        for b in range(b0, b1):
            for a in range(a0, a1):
                assert np.ptp(h[2 * b:2 * b + 3, 2 * a:2 * a + 3]) == 0, (a, b)
                out[b * cols * QUADS + a] = PAVED
    return h, "".join(out)


def jobs():
    """The Plains' tiles in seed order; a kind added goes last, so every older tile keeps its seed."""
    out = []
    for edges in patterns(LAND, [["P"] * 4]):
        # The all-PP tile in variants, so the plain's middle does not repeat; the other patterns once.
        variants = PLAIN_VARIANTS if set(edges) == {"PP"} else 1
        for v in range(variants):
            out.append(("-".join(edges) + f"-plain{v + 1}", None, edges, 1.0 / variants, partial(plain, edges)))
    # Weight 0: the solver lays it only where a strike pins it (GeneratedSites.PinsFor).
    out.append(("airfield", AIRFIELD_CELLS, [BASE_SEAM] * 10, 0.0, partial(set_piece, AIRFIELD_CELLS, airfield_pad, AIRFIELD_PAVED)))
    # Weight 0: the game lays it after its fill as the large base pad (TileSolver.Lay).
    out.append(("base-flat", BASE_CELLS, [BASE_SEAM] * 8, 0.0, partial(set_piece, BASE_CELLS, base_pad, [])))
    return out


if __name__ == "__main__":
    write(LAND)
