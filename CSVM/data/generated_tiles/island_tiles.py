"""The generated islands' landforms, the landform module tile_core writes islands.json from:
python island_tiles.py. tile_core's docstring holds the tile format and what a landform module provides.

The land is low island ground alone: one corner class, the coastal plain (L), whose edges carry one of the
plain seams (PLAIN_SEAMS) at PLAIN metres. The seams differ in the relief and jungle fields they carry, so
the 1 km lattice does not repeat one edge. The game raises the rest (islands_profile.json): the swell's
inland rise lifts the plain toward an island's middle, and the hill field, grown in with that rise, the hills.
The ground is grass (the sand role) on the plain, jungle floor (the scrub role) where the relief rises
past JUNGLE_ABOVE in a second relief field, and rock past the profile's rock_slope. That field is shared across
each seam as the heights' is, so the jungle's patches run on across the tile edges.

A corner may also be sea (S), which the game lays as an archipelago round the islands. A plain to sea
seam crosses at 5 or 6 tenths from the plain (BEACH_AT); its profile is the plain, which tile_core.coast
cuts down to a beach and on to a sea floor SEA_DEPTH below y = 0. A quad wholly under the sea is water.

The set pieces are tile_core's on the plain, their LL seams on every outer edge, so each adds a tile and no seam: the
airfield a strike pins, and the flat base (base-flat) a world lays after its fill as its large base pad. Cliffs, peaks, reefs and jungle valleys are the game's world fields
(PLAN-generated-biomes B9 to B12). A corner class is a letter in CLASSES, the crossings an edge between
two may carry go in seam_names, their heights in seam_profile, and each new tile kind is appended to
jobs(), so the older tiles keep their seeds.
"""

import itertools

import sys
from functools import partial

import numpy as np

sys.dont_write_bytecode = True
# After the flag, so no __pycache__ lands beside the tiles.
from tile_core import (AIRFIELD_CELLS, AIRFIELD_OBJECTS, AIRFIELD_PAINT, AIRFIELD_PAVED, BAND_IN, BASE_CELLS,  # noqa: E402
                       BASE_OBJECTS, CELL, HARBOUR_CELLS, N, PAVED, QUADS, ROCK, SAND, SCRUB, SPACING, WATER, airfield_pad,
                       base_pad, coast, fbm, harbour, harbour_edges, load_profile, outer_edges, parse, patterns, relief, reverse, settle, smoothstep, write)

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

# The all-LL plain tile's variants, each drawn from its own seed. TUNE.
PLAIN_VARIANTS = 4
# The plain seams an edge between two plain corners may carry. Each carries its own relief and jungle field along the
# edge, so neighbouring tiles differ and no one field repeats along every edge. Three take 24 plain and 63 coast
# patterns (87 tiles, 0.5 MB); four would take 165. TUNE.
PLAIN_SEAMS = ["LL", "LLa", "LLb"]

# The shore, as the desert's beach (desert_tiles.py): positions in tenths from the plain corner, the sea
# mask's value where the land starts down, the metres it rises over inside a tile, the band where the
# cut hands over from the mask to the distance, and the sea floor below y = 0. A beach-only coast cuts no
# cliff, so the cliff's two values are the beach's, never read (tile_core.coast with cliff 0). The rise is
# 220 m, not the desert's 380, which marked about 18 % of the land beach (C3's beaches are narrow). TUNE.
BEACH_AT = (5, 6)
BEACH_TOP = 0.16
BEACH_METRES = 220.0
COAST_BAND = 300.0
SEA_DEPTH = 8.0
SEA_CLIFF_TOP = BEACH_TOP
SEA_CLIFF_METRES = BEACH_METRES

BASE_SEAM = "LL"
# No class is high ground yet, so every edge has a port; paths keep under 50 m over the plain.
PATH_HIGH = ""
PATH_LOW = PLAIN + 50.0
PATH_FLOOR = PLAIN

# The set pieces' buildings and paint are tile_core's; a node with no chapter of its own is C2's, so it names C2 here
# over C3, the islands' borrowed chapter.
OBJECTS = {name: [o if len(o) > 6 or o[0] == "model" else o + ("C2",) for o in objects]
           for name, objects in (("airfield", AIRFIELD_OBJECTS), ("base-flat", BASE_OBJECTS))}
PAINT = {"airfield": AIRFIELD_PAINT}


def seam_names(a, b):
    """Every seam an edge from corner a to corner b may carry: a shore at each BEACH_AT between plain and sea,
    each of PLAIN_SEAMS between two plains, else the one seam of its two corners."""
    if a != b and "S" in (a, b):
        names = [f"LS{d}" for d in BEACH_AT]
        return names if a == "L" else [reverse(n) for n in names]
    return PLAIN_SEAMS if a == b == "L" else [a + b]


def seam_profile(label, s):
    """Height and wash along an edge named `label`, flat at its land corner's plain. A sea edge is the plain
    under the sea, which coast cuts down."""
    land = label[1] if label[0] == "S" else label[0]
    return np.full_like(s, CLASSES.get(land, PLAIN)), np.zeros_like(s)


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


def shore(edges, seed):
    """A one-cell coast tile: the plain under the shared relief, cut down to the sea by its sea corners. The sea
    mask's warps are the desert's, faded near the edges so every shore crosses where its seam puts it."""
    rng = np.random.default_rng(seed)
    idx = np.arange(N + 1) * SPACING
    x, z = np.meshgrid(idx, idx)
    seams = [parse(e) for e in edges]
    inner = smoothstep(BAND_IN, 300, np.minimum.reduce([x, CELL - x, z, CELL - z]))
    nu = 1.2 * (fbm(rng, x, z, 450, 3) - 0.5) * inner
    nv = 1.2 * (fbm(rng, x, z, 450, 3) - 0.5) * inner
    rag = 0.3 * (fbm(rng, x, z, 200, 2) - 0.5) * inner * 4
    outer = outer_edges([(0, 0)], edges)
    h, _ = settle(LAND, rng, np.full_like(x, PLAIN), np.zeros_like(x), outer, x, z)
    h = coast(LAND, h, seams, [s[0] for s in seams], x, z, nu, nv, rag, np.zeros_like(h))
    return h, ground(h, relief(LAND, rng, outer, x, z))


def set_piece(cells, pad_at, paved, seed):
    """A set piece on the plain: its level pad (pad_at) at PLAIN easing into the relief before every edge, grass on the
    pad, and its `paved` quads paved."""
    rng = np.random.default_rng(seed)
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
    x, z = np.meshgrid(np.arange(cols * N + 1) * SPACING, np.arange(rows * N + 1) * SPACING)
    outer = outer_edges(cells, [BASE_SEAM] * (2 * (cols + rows)))
    pad = pad_at(rng, x, z)
    # The relief must reach the box's edges whole, or a seam would not meet its neighbour.
    assert pad[0].max() == pad[-1].max() == pad[:, 0].max() == pad[:, -1].max() == 0
    h, _ = settle(LAND, rng, np.full_like(x, PLAIN), np.zeros_like(x), outer, x, z, 1 - pad)
    patch = np.where(pad > 0, -np.inf, relief(LAND, rng, outer, x, z, max(x.max(), z.max())))
    out = list(ground(h, patch))
    for a0, b0, a1, b1 in paved:
        for b in range(b0, b1):
            for a in range(a0, a1):
                assert np.ptp(h[2 * b:2 * b + 3, 2 * a:2 * a + 3]) == 0, (a, b)
                out[b * cols * QUADS + a] = PAVED
    return h, "".join(out)


def port(west, east, seed):
    """The harbour's ground on this coast, its apron paved."""
    h, paved = harbour(LAND, west, east, seed)
    out = list(ground(h, np.full_like(h, -np.inf)))
    for a0, b0, a1, b1 in paved:
        for b in range(b0, b1):
            for a in range(a0, a1):
                assert np.ptp(h[2 * b:2 * b + 3, 2 * a:2 * a + 3]) == 0, (a, b)
                out[b * 2 * QUADS + a] = PAVED
    return h, "".join(out)


def jobs():
    """The islands' tiles in seed order; a kind added goes last, so every older tile keeps its seed."""
    out = []
    plain_set = patterns(LAND, [["L"] * 4])
    # Every corner pattern holding the sea, as the game may lay any; the open sea is "SS-SS-SS-SS". The game lays
    # the sea corners, so one weight serves: a cell's corners leave only its shore positions and plain seams to choose
    # between.
    coast_set = patterns(LAND, [c for c in itertools.product("LS", repeat=4) if "S" in c])

    def first(edges):
        # The tiles laid before the plain seam variants, in their old order: patterns lists them first per corner set.
        return not set(edges) & set(PLAIN_SEAMS[1:])
    for edges in filter(first, plain_set):
        for v in range(PLAIN_VARIANTS):
            out.append(("-".join(edges) + f"-plain{v + 1}", None, edges, 1.0 / PLAIN_VARIANTS, partial(plain, edges)))
    for edges in filter(first, coast_set):
        out.append(("-".join(edges), None, edges, 1.0, partial(shore, edges)))
    for edges in itertools.filterfalse(first, plain_set):
        out.append(("-".join(edges) + "-plain1", None, edges, 1.0, partial(plain, edges)))
    for edges in itertools.filterfalse(first, coast_set):
        out.append(("-".join(edges), None, edges, 1.0, partial(shore, edges)))
    # Weight 0: the solver lays it only where a strike pins it (GeneratedSites.PinsFor).
    out.append(("airfield", AIRFIELD_CELLS, [BASE_SEAM] * 10, 0.0, partial(set_piece, AIRFIELD_CELLS, airfield_pad, AIRFIELD_PAVED)))
    # Weight 0: the game lays it after its fill as the large base pad (TileSolver.Lay).
    out.append(("base-flat", BASE_CELLS, [BASE_SEAM] * 8, 0.0, partial(set_piece, BASE_CELLS, base_pad, [])))
    # Weight 0: a set piece the game lays by rule, one tile per shape of coast it meets.
    for west, east in itertools.product("LS", repeat=2):
        out.append((f"harbour-{west}{east}", HARBOUR_CELLS, harbour_edges(west, east), 0.0, partial(port, west, east)))
    return out


if __name__ == "__main__":
    write(LAND)
