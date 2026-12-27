"""The generated ridge-and-valley Appalachians' landforms, the landform module tile_core writes appalachia.json from:
python appalachia_tiles.py. tile_core's docstring holds the tile format and what a landform module provides.

The land is one corner class, the valley floor (V), whose edges carry one of the floor seams (FLOOR_SEAMS) at FLOOR
metres under a faint relief, as the Plains' plain does. The parallel ridges, their saddles and the floor's fall along
the valleys are one world-space field in the game (the profile's parallel_ridges group), held off pins, so the tiles
carry no corner class or seam for them and the guaranteed-solve set stays the floor's. A ridge as tiles would need a
class per height and a seam per crossing at every heading the seed draws. The ground is meadow (the sand role)
everywhere; the profile's rock rule finds the steep flanks the field raises. The biome lays no sea.

The set pieces are tile_core's on the floor, their VV seams on every outer edge: the airfield a strike pins, and the
flat base (base-flat) a world lays after its fill as its large base pad. Each new tile kind is appended to jobs(), so
the older tiles keep their seeds.
"""

import os
import sys
from functools import partial

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
# After the flag, so no __pycache__ lands beside the tiles.
from tile_core import (AIRFIELD_CELLS, AIRFIELD_OBJECTS, AIRFIELD_PAINT, AIRFIELD_PAVED, BASE_CELLS, BASE_OBJECTS, DAM_CELLS, N,  # noqa: E402
                       PAVED, QUADS, ROCK, SAND, SPACING, airfield_pad, base_pad, dam_basin, load_profile, outer_edges, patterns,
                       settle, write)

# This module is the landform tile_core reads.
LAND = sys.modules[__name__]
BIOME = "appalachia"
PROFILE = load_profile(BIOME)

# The valley floor's height, metres: the floor's fall along a valley, a river's carve and its gaps stay well over the
# profile's beach_top, so no beach is laid inland. TUNE.
FLOOR = 200.0
CLASSES = {"V": FLOOR}

# A faint relief on the floor, as the Plains' plain carries. TUNE.
RELIEF_HEIGHT = 5.0
# As the Plains': tile_core.relief's lattice shift outruns value_noise's slack at a 100 m octave over a 3 km set piece.
RELIEF_WAVE = 500.0
EROSION_PASSES = 6
TALUS_SLOPE = 1.6
EROSION_RATE = 0.25

# The rock rule, the profile's rock_slope, which only the ridges' steepest flanks pass in the game.
CLIFF_SLOPE = PROFILE["rock_slope"]

# The all-VV floor tile's variants, each drawn from its own seed, and the seams an edge between two floors may carry.
# As the Plains' plain: three seams take 24 patterns. TUNE.
FLOOR_VARIANTS = 4
FLOOR_SEAMS = ["VV", "VVa", "VVb"]

BASE_SEAM = "VV"
# No class is high ground, so every edge has a port; paths keep under 50 m over the floor.
PATH_HIGH = ""
PATH_LOW = FLOOR + 50.0
PATH_FLOOR = FLOOR

# The set pieces' buildings and paint are tile_core's; C2 is the borrowed chapter, so they name no chapter of their own.
OBJECTS = {"airfield": AIRFIELD_OBJECTS, "base-flat": BASE_OBJECTS}
PAINT = {"airfield": AIRFIELD_PAINT}


def seam_names(a, b):
    """Every seam an edge from corner a to corner b may carry: each of FLOOR_SEAMS between two floors."""
    assert a == b == "V", (a, b)
    return FLOOR_SEAMS


def seam_profile(label, s):
    """Height and wash along an edge named `label`: flat at the floor."""
    return np.full_like(s, FLOOR), np.zeros_like(s)


def ground(h):
    out = []
    for b in range((h.shape[0] - 1) // 2):
        for a in range((h.shape[1] - 1) // 2):
            q = h[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2]
            out.append(ROCK if (q.max() - q.min()) / (2 * SPACING) > CLIFF_SLOPE else SAND)
    return "".join(out)


def floor(edges, seed):
    """A one-cell floor tile: the floor pinned to its seams under the shared relief."""
    rng = np.random.default_rng(seed)
    idx = np.arange(N + 1) * SPACING
    x, z = np.meshgrid(idx, idx)
    h, _ = settle(LAND, rng, np.full_like(x, FLOOR), np.zeros_like(x), outer_edges([(0, 0)], edges), x, z)
    return h, ground(h)


def set_piece(cells, pad_at, paved, seed):
    """A set piece on the floor: its level pad (pad_at) at FLOOR easing into the relief before every edge, and its
    `paved` quads paved."""
    rng = np.random.default_rng(seed)
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
    x, z = np.meshgrid(np.arange(cols * N + 1) * SPACING, np.arange(rows * N + 1) * SPACING)
    outer = outer_edges(cells, [BASE_SEAM] * (2 * (cols + rows)))
    pad = pad_at(rng, x, z)
    # The relief must reach the box's edges whole, or a seam would not meet its neighbour.
    assert pad[0].max() == pad[-1].max() == pad[:, 0].max() == pad[:, -1].max() == 0
    h, _ = settle(LAND, rng, np.full_like(x, FLOOR), np.zeros_like(x), outer, x, z, 1 - pad)
    out = list(ground(h))
    for a0, b0, a1, b1 in paved:
        for b in range(b0, b1):
            for a in range(a0, a1):
                assert np.ptp(h[2 * b:2 * b + 3, 2 * a:2 * a + 3]) == 0, (a, b)
                out[b * cols * QUADS + a] = PAVED
    return h, "".join(out)


def dam(seed):
    """The dam's block: dam_basin's hills and valley on the floor, its VV seams on every outer edge."""
    rng = np.random.default_rng(seed)
    x, z = np.meshgrid(np.arange(3 * N + 1) * SPACING, np.arange(3 * N + 1) * SPACING)
    outer = outer_edges(DAM_CELLS, [BASE_SEAM] * 12)
    h, _ = settle(LAND, rng, FLOOR + dam_basin(rng, x, z), np.zeros_like(x), outer, x, z)
    return h, ground(h)


def jobs():
    """The biome's tiles in seed order; a kind added goes last, so every older tile keeps its seed."""
    out = []
    for edges in patterns(LAND, [["V"] * 4]):
        # The all-VV tile in variants, so the floor's middle does not repeat; the other patterns once.
        variants = FLOOR_VARIANTS if set(edges) == {"VV"} else 1
        for v in range(variants):
            out.append(("-".join(edges) + f"-floor{v + 1}", None, edges, 1.0 / variants, partial(floor, edges)))
    # Weight 0: the solver lays it only where a strike pins it (GeneratedSites.PinsFor).
    out.append(("airfield", AIRFIELD_CELLS, [BASE_SEAM] * 10, 0.0, partial(set_piece, AIRFIELD_CELLS, airfield_pad, AIRFIELD_PAVED)))
    # Weight 0: the game lays it after its fill as the large base pad (TileSolver.Lay).
    out.append(("base-flat", BASE_CELLS, [BASE_SEAM] * 8, 0.0, partial(set_piece, BASE_CELLS, base_pad, [])))
    # Weight 0: a set piece the game lays by rule.
    out.append(("dam", DAM_CELLS, [BASE_SEAM] * 12, 0.0, dam))
    return out


if __name__ == "__main__":
    write(LAND)
