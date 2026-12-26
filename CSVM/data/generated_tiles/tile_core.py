"""The shared core of the generated-world tile tool. A biome's landform module (desert_tiles.py for the
desert) says what its ground does; this core turns that into the tile file SeamTiles reads, <biome>.json
beside the module, and holds no biome's names or values. Run the landform module to write its tiles.

A tile covers a 1 km cell (CELL). Its heights are sampled every 32 m (33 x 33 per cell, row-major from -z,
then -x), and the ground of each 64 m quad is a role code (SAND to PAVED, the game's GeneratedWorld.Ground).
Its edges are walked +x, +z, -x, -z, counter-clockwise seen from +y, and each carries a seam name: the two
corner classes the edge runs between in walk order, then any flag letters of the landform's own, then the
position of a crossing in tenths of the walk. The neighbour reads the same edge reversed (reverse). The sea
corner is "S" in every biome, as the game lays it (GeneratedWorld's sea corners); the other classes are the
landform's.

Every seam name fixes the height along its edge (profile), and each tile's heights are pinned to those
profiles near its edges (pin_edges), so two tiles with the same seam meet exactly. settle pins, adds the
gentle relief, a field each seam shares with its neighbour (relief), and erodes. patterns lists one tile for
every assignment of seam names that agrees at the corners, up to rotation (PLAN-generated-worlds decision 9),
which means any grid of corners and crossings has a tile for each cell.

A multi-cell tile lists its footprint as "cells", (x, z) cells from its bounding box's low corner. Its
heights and ground cover the whole box, and "edges" holds one seam per outer unit edge (outer_edges), each
pinned like a one-cell tile's. A tile may list "objects", the chapter nodes standing on it by name
(add_objects), "paint", textures over its paved quads (add_paint), and "paths", the AI path pieces from its
ports to a hub (add_paths).

The landform module, `land` below, provides:
  BIOME                  its name: the file's "biome" and stem, and its profile <BIOME>_profile.json
  BASE_SEAM              the seam on a strike's pinned tile, the file's "base_seam"
  seam_names(a, b)       every seam an edge from corner class a to b may carry, its crossings
  seam_profile(n, s)     height and wash along seam n at s = 0..1 of its walk, asked only for the one of
                         n and reverse(n) that sorts first, so both sides read one profile
  RELIEF_HEIGHT, RELIEF_WAVE                 the gentle relief's height and wavelength, metres
  EROSION_PASSES, TALUS_SLOPE, EROSION_RATE  erode's passes, steepest slope and rate
  PATH_HIGH, PATH_LOW, PATH_FLOOR            corner classes an edge between two of has no port, the
                                             height paths stay under, the height their climb counts from
  OBJECTS, PAINT         what stands on and what is painted over tiles, by tile name
  BEACH_TOP, SEA_CLIFF_TOP, BEACH_METRES, SEA_CLIFF_METRES, COAST_BAND, SEA_DEPTH
                         the sea cut's shape (coast), for a landform whose tiles hold sea corners
  jobs()                 its tiles in order, each (name, cells or None, edges, weight, make), make(seed)
                         giving the heights over the tile's box and its ground string. Tile k takes seed
                         SEED + k, so a kind added last keeps every older tile's seed and the solver its
                         old worlds.
"""

import collections
import heapq
import itertools
import json
import os
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))

CELL = 1024.0
N = 32
SPACING = CELL / N
QUADS = 16
SEED = 100

# The ground role each quad's code names; a biome's profile says what each draws.
SAND, SCRUB, ROCK, WATER, PAVED = "0", "1", "2", "3", "4"

# Within BAND_IN of an edge the height is the seam profile, by BAND_OUT the tile's own. A landform's
# profiles are flat for the first BAND_OUT at either end, so two edges agree near their corner.
BAND_IN = 32.0
BAND_OUT = 160.0

# How far from an edge the seam's own relief field hands over to the tile's (relief). A handover within
# 160 m doubled the slope there, which drew a square ring in hill shading.
RELIEF_BAND = 640.0
# Value noise spreads less between its lattice points, so a lattice lined up with every tile
# would repeat that per tile. Each field shifts its lattice by up to this, within value_noise's slack.
LATTICE_SHIFT = 250.0

# Each edge walks from one corner to the next; corners as (u, v) in tile units.
CORNERS = [(1, 0), (1, 1), (0, 1), (0, 0)]


def smoothstep(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def value_noise(rng, x, wavelength, z=None, extent=CELL):
    """Smooth 0..1 noise over metres x (and z) up to `extent`, one lattice point per wavelength."""
    fx = np.asarray(x, dtype=float) / wavelength
    size = int(np.ceil(extent / wavelength)) + 3
    lattice = rng.random((size, size))
    xi = np.floor(fx).astype(int)
    tx = smoothstep(0, 1, fx - xi)
    if z is None:
        row = lattice[0]
        return row[xi] + (row[xi + 1] - row[xi]) * tx
    fz = np.asarray(z, dtype=float) / wavelength
    zi = np.floor(fz).astype(int)
    tz = smoothstep(0, 1, fz - zi)
    a = lattice[zi, xi] + (lattice[zi, xi + 1] - lattice[zi, xi]) * tx
    b = lattice[zi + 1, xi] + (lattice[zi + 1, xi + 1] - lattice[zi + 1, xi]) * tx
    return a + (b - a) * tz


def fbm(rng, x, z, wavelength, octaves, extent=CELL):
    total, weight, out = 0.0, 0.5, 0.0
    for _ in range(octaves):
        out = out + value_noise(rng, x, wavelength, z, extent) * weight
        total += weight
        wavelength /= 2
        weight /= 2
    return out / total


def reverse(label):
    """The name the neighbour reads for the same edge: corners swapped, and a crossing at tenth d
    of this walk sits at tenth 10 - d of the other."""
    tail = label[2:]
    if tail[-1:].isdigit():
        tail = tail[:-1] + str(10 - int(tail[-1]))
    return label[1] + label[0] + tail


def parse(label):
    """Corners a and b, the flag letters after them, and the crossing's position 0..1 (0.5 if none)."""
    digit = label[-1].isdigit()
    return label[0], label[1], label[2:-1] if digit else label[2:], int(label[-1]) / 10 if digit else 0.5


def bend(t, p):
    """0..1 onto 0..1, smooth and rising, with p landing on 0.5: moves a crossing from the middle
    to p. Rises for p in 0.29..0.71."""
    return t + (0.5 - p) / (p * (1 - p)) * t * (1 - t)


def profile(land, label, s):
    """Height and wash along an edge named `label`, at s = 0..1 in the edge's own walk. Depends on
    the name alone, and reads the same from the other side: profile(reverse(n), 1 - s) equals
    profile(n, s), because one of the pair is computed from the other."""
    rev = reverse(label)
    return land.seam_profile(rev, 1 - s) if rev < label else land.seam_profile(label, s)


def seam_relief(land, label, s, t):
    """Zero-mean relief about an edge, s along its walk and t metres off it, positive into the
    tile. Both tiles read one field: relief(reverse(n), 1 - s, -t) equals relief(n, s, t)."""
    rev = reverse(label)
    if rev < label:
        return seam_relief(land, rev, 1 - s, -t)
    # Past the band its weight is zero; the clip keeps the noise lattice small.
    t = np.clip(t, -RELIEF_BAND, RELIEF_BAND)
    rng = np.random.default_rng(zlib.crc32(label.encode()))
    shift = rng.random() * LATTICE_SHIFT
    f = fbm(rng, s * CELL + shift, RELIEF_BAND + t, land.RELIEF_WAVE, 3) - 0.5
    if rev == label:
        # Read the same from both sides, so the field is symmetric through the edge's middle.
        rng = np.random.default_rng(zlib.crc32(label.encode()))
        shift = rng.random() * LATTICE_SHIFT
        f = (f + fbm(rng, (1 - s) * CELL + shift, RELIEF_BAND - t, land.RELIEF_WAVE, 3) - 0.5) / np.sqrt(2)
    return f


def relief(land, rng, outer, x, z, extent=CELL):
    """The gentle relief over the whole tile. Near an edge it is the seam's own field, which the
    neighbour continues, so the seam shows neither berm nor frame; weights keep its spread even."""
    sx, sz = rng.random(2) * LATTICE_SHIFT
    fields, weights, own = [fbm(rng, x + sx, z + sz, land.RELIEF_WAVE, 3, extent) - 0.5], [], 1.0
    for cx, cz, k, label in outer:
        s, d, span = unit_frame(cx, cz, k, x, z)
        near = (1 - smoothstep(0, RELIEF_BAND, d)) * span
        own = own * (1 - near)
        # Zero along the perpendicular edges, where the corner's other seam takes over.
        weights.append(near * smoothstep(0, RELIEF_BAND, s * CELL) * smoothstep(0, RELIEF_BAND, (1 - s) * CELL))
        fields.append(seam_relief(land, label, np.clip(s, 0, 1), d))
    weights.insert(0, own)
    total = sum(f * w for f, w in zip(fields, weights))
    return land.RELIEF_HEIGHT * 2 * total / np.sqrt(sum(w * w for w in weights) + 1e-3)


def edge_frame(k, u, v):
    """Edge k's walk position s and the distance to it in metres, for tile coordinates u, v."""
    return [(v, (1 - u) * CELL), (1 - u, (1 - v) * CELL), (1 - v, u * CELL), (u, v * CELL)][k]


def unit_frame(cx, cz, k, x, z):
    """edge_frame for side k of footprint cell (cx, cz) at footprint metres x, z, and 1 where the
    point faces that unit edge's own span. A one-cell tile always does."""
    s, d = edge_frame(k, x / CELL - cx, z / CELL - cz)
    return s, d, ((s >= 0) & (s <= 1) & (d >= 0)).astype(float)


def outer_edges(cells, edges):
    """A footprint's outer unit edges as (cx, cz, k, seam): cells in order, each cell's sides +x,
    +z, -x, -z, skipping sides another cell of the footprint covers. SeamTiles reads `edges` so."""
    step = [(1, 0), (0, 1), (-1, 0), (0, -1)]
    out = []
    for cx, cz in cells:
        for k, (dx, dz) in enumerate(step):
            if (cx + dx, cz + dz) not in cells:
                out.append((cx, cz, k, edges[len(out)]))
    assert len(out) == len(edges), (cells, edges)
    return out


def segment_distance(px, pz, ax, az, bx, bz):
    dx, dz = bx - ax, bz - az
    t = np.clip(((px - ax) * dx + (pz - az) * dz) / (dx * dx + dz * dz), 0, 1)
    return np.hypot(px - (ax + t * dx), pz - (az + t * dz)), t


def curve_distance(px, pz, a, c, b, steps=16):
    """Distance to the quadratic curve from a to b pulled toward c, and 0..1 along it there."""
    t = np.linspace(0, 1, steps + 1)[:, None]
    pts = (1 - t) ** 2 * np.array(a) + 2 * t * (1 - t) * np.array(c) + t ** 2 * np.array(b)
    best, along = np.full_like(px, np.inf), np.zeros_like(px)
    for k in range(steps):
        d, f = segment_distance(px, pz, *pts[k], *pts[k + 1])
        closer = d < best
        best, along = np.where(closer, d, best), np.where(closer, (k + f) / steps, along)
    return best, along


def pin_edges(land, h, wash, outer, x, z):
    for cx, cz, k, label in outer:
        s, d, span = unit_frame(cx, cz, k, x, z)
        ph, pw = profile(land, label, np.clip(s, 0, 1))
        w = (1 - smoothstep(BAND_IN, BAND_OUT, d)) * span
        h = h * (1 - w) + ph * w
        wash = wash * (1 - w) + pw * w
    return h, wash


def erode(land, h):
    rows, cols = h.shape
    max_step = land.TALUS_SLOPE * SPACING
    for _ in range(land.EROSION_PASSES):
        delta = np.zeros_like(h)
        for j in range(1, rows - 1):
            for i in range(1, cols - 1):
                low, low_h = None, h[j, i]
                for dj, di in ((0, -1), (0, 1), (-1, 0), (1, 0)):
                    if h[j + dj, i + di] < low_h:
                        low, low_h = (j + dj, i + di), h[j + dj, i + di]
                step = h[j, i] - low_h
                if low is not None and step > max_step:
                    move = (step - max_step) * 0.5 * land.EROSION_RATE
                    delta[j, i] -= move
                    delta[low] += move
        h = h + delta
    return h


def settle(land, rng, h, wash, outer, x, z, keep=1.0):
    """A tile's landforms h and wash over its box (x, z) finished: the seam profiles pin them, the
    relief, already shared across each seam and scaled by `keep`, rides on top, and erosion wears
    the sum, pinned again so every seam still meets its neighbour."""
    h, wash = pin_edges(land, h, wash, outer, x, z)
    r = relief(land, rng, outer, x, z, max(x.max(), z.max())) * keep
    h, wash = pin_edges(land, erode(land, h + r) - r, wash, outer, x, z)
    return h + r, wash


def outline(rng, theta, radius, rough=0.25):
    """A ragged closed outline: the radius at each angle, from a few random harmonics."""
    r = np.ones_like(theta)
    for k in (2, 3, 5, 8, 13):
        r = r + rough / k ** 0.7 * (rng.random() * 2 - 1) * np.cos(k * theta + rng.random() * 2 * np.pi)
    return radius * r


# Set pieces, the multi-cell flat tiles every biome lays the same way on its own plain (PLAN-generated-biomes C15).
# The flat base ("base-flat"): 2 x 2 cells, (x, z) from the footprint's low corner, the plain seam on its eight outer
# unit edges, a pad of BASE_PAD metres (ragged by about 12 %) easing over BASE_EASE into the relief: the large base pad,
# a level patch over 1 km across that a world lays after its fill (GeneratedWorld's pads.large).
BASE_CELLS = [(0, 0), (1, 0), (0, 1), (1, 1)]
BASE_EDGES = 8
BASE_PAD = 650.0
BASE_EASE = 220.0

# The airfield a strike pins: 3 x 2 cells, the plain seam on its ten outer unit edges, a level pad over AIRFIELD_PAD
# (x0, z0, x1, z1 metres from the box's low corner) with a ragged rim about AIRFIELD_RAG wide, easing over BASE_EASE to
# zero before the box's edges. AIRFIELD_PAVED lists its paved quads (a0, b0, a1, b1, 64 m quads, ends exclusive): a
# 1280 x 64 m runway, a taxiway and an apron reaching back under the hangars. Paved ground is where no clutter, stone
# or plant grows. TUNE.
AIRFIELD_CELLS = [(x, z) for z in range(2) for x in range(3)]
AIRFIELD_PAD = (640.0, 320.0, 2432.0, 1664.0)
AIRFIELD_RAG = 50.0
AIRFIELD_PAVED = [(14, 24, 34, 25), (30, 22, 31, 24), (26, 18, 34, 22)]

# What stands on each set piece: (kind, name, x, z, heading, radius[, chapter]), as a landform's OBJECTS. A node with no
# chapter is C2's, and a model is one of GeneratedModels'. The base is a small outpost round the pad's middle. The
# airfield's hangars stand on the apron's south side under a row of lamps, C2's two big sound stages beside C1's airport
# hangars, each heading turning its doors and signboard toward the runway (+z), so a pilot on the field sees the fronts.
# The control tower (airfield.py) stands on the grass past the apron's east end, its front to the runway too, clear of the
# paving and of every path flown there. C1's water tower and C2's radio masts stand beyond it, and C1's fuel depot well
# south-west. TUNE.
BASE_OBJECTS = [
    ("node", "filmbuild08.flt", 860.0, 1150.0, 90.0, 60.0),
    ("node", "filmbuild01.flt", 760.0, 980.0, 0.0, 36.0),
    ("node", "filmbuild01.flt", 830.0, 980.0, 0.0, 36.0),
    ("node", "filmbuild08.flt", 860.0, 1230.0, 90.0, 60.0),
    ("node", "radiofarm", 1330.0, 820.0, 0.0, 50.0),
    ("node", "apbuild03.flt", 1000.0, 880.0, 0.0, 8.0),
    ("node", "apbuild03.flt", 1030.0, 880.0, 0.0, 8.0),
    ("node", "apbuild03.flt", 1060.0, 880.0, 0.0, 8.0),
    ("node", "resbuild04.flt", 1080.0, 1250.0, 90.0, 12.0),
    ("node", "resbuild04.flt", 1110.0, 1250.0, 90.0, 12.0),
]
AIRFIELD_OBJECTS = [
    ("node", "filmbuild08.flt", 1720.0, 1210.0, 0.0, 60.0),
    ("node", "filmbuild08.flt", 1800.0, 1210.0, 0.0, 60.0),
    ("node", "aphngr02.flt", 1890.0, 1240.0, 0.0, 34.0, "C1"),
    ("node", "aphngr01.flt", 1960.0, 1245.0, 270.0, 18.0, "C1"),
    ("node", "apbuild01.flt", 2005.0, 1248.0, 270.0, 12.0, "C1"),
    ("node", "apbuild01.flt", 2035.0, 1248.0, 270.0, 12.0, "C1"),
    ("node", "aphngr02.flt", 2100.0, 1240.0, 0.0, 34.0, "C1"),
    ("model", "control_tower", 2230.0, 1330.0, 0.0, 8.0),
    ("node", "ap_h2otwr.flt", 2280.0, 1220.0, 0.0, 6.0, "C1"),
    ("node", "radiofarm", 2330.0, 1400.0, 0.0, 50.0),
    ("node", "fuel_station.flt", 1000.0, 640.0, 0.0, 150.0, "C1"),
    ("node", "fuel_truck01", 1600.0, 1300.0, 90.0, 10.0, "C1"),
] + [("node", "ap_lightpole.flt", 1696.0 + 64.0 * k, 1271.0, 0.0, 2.0, "C1") for k in range(8)]

# The textures over the airfield's paved quads in draw order, as a landform's PAINT: C1's own, tarmac01 (a 64 m runway,
# dashed centre line, one repeat across) with tarmac_lines thresholds and tarmac_skid01 touchdown marks, tarmac_road01 (a
# yellow-lined taxiway), tarmac06 apron under tarmac_planespot. The last field of the runway is the span of v its width
# takes: tarmac01 carries a 5 m sand verge each side (rows 0..10 of 128), which crossed the taxiway's mouth.
AIRFIELD_RUNWAY_ACROSS = (11.0 / 128.0, 117.0 / 128.0)
AIRFIELD_PAINT = [
    ("C1", "tarmac01", (960.0, 1536.0, 2112.0, 1600.0), "x", 64.0, False, AIRFIELD_RUNWAY_ACROSS),
    ("C1", "tarmac_lines", (896.0, 1536.0, 960.0, 1600.0), "z", 64.0, False),
    ("C1", "tarmac_lines", (2112.0, 1536.0, 2176.0, 1600.0), "z", 64.0, False),
    ("C1", "tarmac_skid01", (960.0, 1536.0, 1216.0, 1600.0), "z", 64.0, True),
    ("C1", "tarmac_skid01", (1856.0, 1536.0, 2112.0, 1600.0), "z", 64.0, True),
    ("C1", "tarmac_road01", (1920.0, 1408.0, 1984.0, 1536.0), "z", 64.0, False),
    ("C1", "tarmac06", (1664.0, 1152.0, 2176.0, 1408.0), "x", 64.0, False),
    ("C1", "tarmac_planespot", (1664.0, 1280.0, 2176.0, 1408.0), "x", 128.0, True),
]


def base_pad(rng, x, z):
    """The base's pad (BASE_CELLS): level ground about 1.3 km across in the footprint's middle, 1 on it."""
    mx, mz = x.max() / 2, z.max() / 2
    rim = outline(rng, np.arctan2(z - mz, x - mx), BASE_PAD, 0.12)
    return smoothstep(rim + BASE_EASE, rim, np.hypot(x - mx, z - mz))


def airfield_pad(rng, x, z):
    """The airfield's pad: AIRFIELD_PAD level, its ragged rim easing out by BASE_EASE."""
    x0, z0, x1, z1 = AIRFIELD_PAD
    mx, mz = (x0 + x1) / 2, (z0 + z1) / 2
    out = np.hypot(np.maximum(np.abs(x - mx) - (x1 - x0) / 2, 0), np.maximum(np.abs(z - mz) - (z1 - z0) / 2, 0))
    rim = outline(rng, np.arctan2(z - mz, x - mx), AIRFIELD_RAG, 0.5)
    return smoothstep(rim + BASE_EASE, rim, out)


# The harbour: 2 x 2 cells, open sea along the box's -z side and land along its +z side. Its west and east side points
# are land (the shore runs in a bay between two headlands) or sea (the port stands out on a cape). Every outer edge
# carries a seam the biome's coasts have. The apron is level at HARBOUR_DECK over the sea behind a straight quay line at
# HARBOUR_APRON's -z side, and the land rises behind it to the plain. TUNE.
HARBOUR_CELLS = [(0, 0), (1, 0), (0, 1), (1, 1)]
HARBOUR_APRON = (512.0, 1024.0, 1536.0, 1408.0)
HARBOUR_DECK = 5.0
HARBOUR_RISE = 640.0


def harbour_edges(west, east):
    """The harbour's outer seams in outer_edges' order, for its side points' classes (L or S)."""
    seam = lambda a, b: a + b if a == b else f"{a}{b}5"
    return [seam(west, "S"), "SS", seam("S", east), "SS", "LL", seam("L", west), seam(east, "L"), "LL"]


def harbour(land, west, east, seed):
    """The harbour's heights, and its paved quads (a0, b0, a1, b1). Within COAST_BAND of the box's edges the cut follows the
    corners' mask, as coast's does, so every seam meets."""
    rng = np.random.default_rng(seed)
    side = 2 * CELL
    x, z = np.meshgrid(np.arange(2 * N + 1) * SPACING, np.arange(2 * N + 1) * SPACING)
    outer = outer_edges(HARBOUR_CELLS, harbour_edges(west, east))
    plain, _ = settle(land, rng, profile(land, "LL", np.zeros_like(x))[0], np.zeros_like(x), outer, x, z)
    # The sea share of the 3 x 3 corners, bilinear in each cell: every crossing stands at the middle of its edge.
    corners = np.array([[1, 1, 1], [west == "S", 0, east == "S"], [0, 0, 0]], dtype=float)
    ci, cj = np.minimum((x // CELL).astype(int), 1), np.minimum((z // CELL).astype(int), 1)
    u, v = x / CELL - ci, z / CELL - cj
    sea = ((corners[cj, ci] * (1 - u) + corners[cj, ci + 1] * u) * (1 - v)
           + (corners[cj + 1, ci] * (1 - u) + corners[cj + 1, ci + 1] * u) * v)
    rim = (plain + land.SEA_DEPTH) * smoothstep(0.5, land.BEACH_TOP, sea) - land.SEA_DEPTH
    # Inside, the shore swings from each side's crossing to the quay's ends, its metres worn by noise off the quay.
    x0, z0, x1, z1 = HARBOUR_APRON
    at = {"L": 0.5 * CELL, "S": 1.5 * CELL}
    run = np.arange(0, side + 1, 16.0)
    line = (z0 + (at[west] - z0) * smoothstep(x0 - 32, x0 - 380, run) + (at[east] - z0) * smoothstep(x1 + 32, x1 + 380, run))
    far = np.hypot(x[..., None] - run, z[..., None] - line).min(-1)
    off = np.hypot(np.maximum(np.maximum(x0 - x, x - x1), 0), np.maximum(np.maximum(z0 - z, z - z1), 0))
    wear = fbm(rng, x, z, 520, 4, side) - 0.5
    shore = np.where(z > np.interp(x, run, line), far, -far) + 420 * wear * smoothstep(40, 300, off)
    beach = (plain + land.SEA_DEPTH) * smoothstep(0, land.BEACH_METRES, shore) - land.SEA_DEPTH
    # Behind the apron the land climbs to the plain in uneven spurs; beside it the shore keeps the deck's height.
    rise = HARBOUR_DECK + (plain - HARBOUR_DECK) * smoothstep(0, 1, off / HARBOUR_RISE + 1.5 * wear * smoothstep(60, 360, off))
    inside = np.minimum(np.maximum(beach, np.where((off < 100) & (z >= z0), HARBOUR_DECK, -land.SEA_DEPTH)), rise)
    inside = np.where(off == 0, HARBOUR_DECK, np.where((x >= x0) & (x <= x1) & (z < z0), -land.SEA_DEPTH, inside))
    d = np.minimum.reduce([x, side - x, z, side - z])
    edge = 1 - smoothstep(BAND_IN, land.COAST_BAND, d)
    quad = CELL / QUADS
    return rim * edge + inside * (1 - edge), [tuple(int(c / quad) for c in HARBOUR_APRON)]


# The dam's block: 3 x 3 cells of hills on the plain seam, falling to it before every edge. A winding valley with two side
# coves drains to the +z side, and the dam's line crosses its mouth along x at DAM_LINE, which the profile's set_pieces
# names too, with the wall's size and the lake's level. Heights are over the floor. TUNE.
DAM_CELLS = [(x, z) for z in range(3) for x in range(3)]
DAM_LINE = (1536.0, 1984.0)
DAM_HILLS = 200.0


def dam_basin(rng, x, z):
    """The dam block's height over its floor."""
    side = 3 * CELL
    dx, dz = DAM_LINE
    big = fbm(rng, x, z, 900, 4, side) - 0.5
    fine = fbm(rng, x, z, 380, 3, side) - 0.5
    e = np.minimum.reduce([x, side - x, z, side - z])
    # Rounded box corners, so the block's foot shows no square.
    cx, cz = np.abs(x - side / 2) / (side / 2), np.abs(z - side / 2) / (side / 2)
    e = np.minimum(e, side / 2 * (1 - (cx ** 3 + cz ** 3) ** (1 / 3)))
    hills = (DAM_HILLS + 190 * big) * smoothstep(170, 1000, e + 420 * big)
    ways = [  # from, bend, to, the bottom at either end, half the floor's width at either end, the sides' slope
        ((dx, side), (dx + 160, 2560), (dx, dz), 0.0, 1.0, 230.0, 60.0, 0.5),
        ((dx, dz), (1800, 1500), (1330, 1180), 1.0, 8.0, 60.0, 130.0, 0.5),
        ((1330, 1180), (930, 900), (1200, 430), 8.0, 75.0, 130.0, 40.0, 0.42),
        ((1600, 1500), (2040, 1400), (2420, 900), 5.0, 80.0, 100.0, 40.0, 0.42),
        ((1270, 1130), (950, 1330), (560, 1260), 9.0, 80.0, 90.0, 35.0, 0.42),
        ((1500, 1650), (1200, 1800), (880, 1720), 4.0, 85.0, 60.0, 30.0, 0.45),
    ]
    valley = np.full_like(x, np.inf)
    for a, bend_at, b, low, high, wide0, wide1, steep in ways:
        d, t = curve_distance(x, z, a, bend_at, b)
        # The sides wander, but not at the dam, whose abutments need them where the line says.
        near = smoothstep(120, 420, np.hypot(x - dx, z - dz))
        out = np.maximum(d + 260 * fine * near - (wide0 + (wide1 - wide0) * t), 0)
        # A side valley's floor climbs late, so the lake backs well up it.
        valley = np.minimum(valley, low + (high - low) * t ** 2.5 + steep * out * out / (out + 45))
    k = 24.0
    soft = np.clip(0.5 + 0.5 * (hills - valley) / k, 0, 1)
    h = hills * (1 - soft) + valley * soft - k * soft * (1 - soft)
    return np.maximum(h, 0) * smoothstep(0, 200, e)


def corner_mask(values, wu, wv):
    """The corners' values, bilinear at warped tile positions wu, wv."""
    return (values[(0, 0)] * (1 - wu) * (1 - wv) + values[(1, 0)] * wu * (1 - wv)
            + values[(1, 1)] * wu * wv + values[(0, 1)] * (1 - wu) * wv)


def joined(mask, starts):
    """The part of a boolean sample grid joined to the (row, column) starts through 4-neighbours."""
    out = np.zeros_like(mask)
    todo = [s for s in starts if mask[s]]
    while todo:
        j, i = todo.pop()
        if out[j, i]:
            continue
        out[j, i] = True
        todo += [(b, a) for b, a in ((j - 1, i), (j + 1, i), (j, i - 1), (j, i + 1))
                 if 0 <= b < mask.shape[0] and 0 <= a < mask.shape[1] and mask[b, a] and not out[b, a]]
    return out


def coast(land, h, seams, corners, x, z, nu, nv, rag, cliff):
    """Land heights h cut down to the sea. The sea mask is the sea corners' share, bent to pass its
    shore (0.5) at each coast seam's position and warped by nu, nv and rag as the landform warps its own
    masks. Where `cliff` is 1 the land drops in a sea cliff; where 0 it steps down to a beach. Near an edge
    the cut follows the mask, unwarped there, so it depends on the seam alone; inside, the distance to the
    sea, since the warp packed the mask's beach band as steep as rock."""
    u, v = x / CELL, z / CELL
    p = [s[3] if (s[0] == "S") != (s[1] == "S") else 0.5 for s in seams]
    bu = bend(u, p[3] + (1 - p[1] - p[3]) * v)
    bv = bend(v, 1 - p[2] + (p[0] - 1 + p[2]) * u)
    sea = corner_mask({c: float(corners[k] == "S") for k, c in enumerate(CORNERS)},
                      np.clip(bu + nu, 0, 1), np.clip(bv + nv, 0, 1))
    sea = sea + rag * sea * (1 - sea)
    by_mask = (1 - cliff) * smoothstep(0.5, land.BEACH_TOP, sea) + cliff * smoothstep(0.5, land.SEA_CLIFF_TOP, sea)
    # The warps can raise a pond of sea inland, a pit to sea level; only sea joined to a sea corner counts.
    wet = joined(sea >= 0.5, [(N * (c[1]), N * c[0]) for k, c in enumerate(CORNERS) if corners[k] == "S"])
    by_mask = np.where((sea >= 0.5) & ~wet, 1.0, by_mask)
    if wet.any():
        # Metres to the nearest sea sample, less half a sample for the shore between.
        d = np.hypot(x[..., None] - x[wet], z[..., None] - z[wet]).min(-1) - SPACING / 2
    else:
        d = np.full_like(x, np.inf)
    by_distance = (1 - cliff) * smoothstep(0, land.BEACH_METRES, d) + cliff * smoothstep(0, land.SEA_CLIFF_METRES, d)
    edge = np.maximum.reduce([1 - smoothstep(BAND_IN, land.COAST_BAND, edge_frame(k, u, v)[1]) for k in range(4)])
    return (h + land.SEA_DEPTH) * (by_mask * edge + by_distance * (1 - edge)) - land.SEA_DEPTH


def rotation_key(items):
    return min(tuple(items[(k + r) % 4] for k in range(4)) for r in range(4))


def patterns(land, corner_sets):
    """Every four seam names that agree at their corners, one per rotation class, over each corner
    assignment in `corner_sets` in turn. The assignments must hold every one the game can lay, or a grid
    may have a cell no tile fits."""
    seen, out = set(), []
    for corners in corner_sets:
        choices = [land.seam_names(corners[k], corners[(k + 1) % 4]) for k in range(4)]
        for edges in itertools.product(*choices):
            key = rotation_key(edges)
            if key not in seen:
                seen.add(key)
                out.append(list(edges))
    return out


def coarse(edges):
    """A pattern's seams without their crossing positions, up to rotation."""
    return rotation_key([e.rstrip("0123456789") for e in edges])


def shares(found):
    """How many of the patterns each coarse pattern holds. A landform divides a pattern's weight by its
    coarse pattern's count, so adding crossing positions keeps the balance of corners and flags."""
    return collections.Counter(coarse(edges) for edges in found)


def load_profile(biome):
    """The biome's profile beside its tiles, the file the game reads (BiomeProfile). A landform module takes
    from it only the values the game shares, such as rock_slope; the rest of its values are its own."""
    with open(os.path.join(HERE, f"{biome}_profile.json"), encoding="utf-8") as f:
        return json.load(f)


def add_objects(land, tiles):
    """Writes land.OBJECTS into their tiles as "objects", after checking each stands in its box on open ground:
    no rock under it and no more than a 10 % rise across its radius. Paving may be: the airfield's hangars stand on
    their apron."""
    by_name = {t["name"]: t for t in tiles}
    for tile_name, objects in land.OBJECTS.items():
        t = by_name[tile_name]
        cols = max(c[0] for c in t.get("cells", [[0, 0]])) + 1
        rows = max(c[1] for c in t.get("cells", [[0, 0]])) + 1
        h = np.array(t["heights"]).reshape(rows * N + 1, cols * N + 1)
        out = []
        for kind, name, x, z, heading, radius, *chapter in objects:
            i, j = int(round(x / SPACING)), int(round(z / SPACING))
            reach = max(1, int(np.ceil(radius / SPACING)))
            near = h[max(0, j - reach):j + reach + 1, max(0, i - reach):i + reach + 1]
            quad = t["ground"][int(z // (CELL / QUADS)) * cols * QUADS + int(x // (CELL / QUADS))]
            if not (0 <= x <= cols * CELL and 0 <= z <= rows * CELL) or quad == ROCK or near.max() - near.min() > 0.2 * radius:
                raise ValueError(f"{tile_name}: {name} at ({x}, {z}) is off its box, on rock or on a slope (paving is allowed)")
            out.append({"kind": kind, "name": name, "x": x, "z": z, "heading": heading, "radius": radius}
                       | ({"chapter": chapter[0]} if chapter else {}))
        t["objects"] = out


def add_paint(land, tiles):
    """Writes land.PAINT into its tiles as "paint", after checking each rectangle lies on paved quads only."""
    by_name = {t["name"]: t for t in tiles}
    step = CELL / QUADS
    for tile_name, paints in land.PAINT.items():
        t = by_name[tile_name]
        cols = max(c[0] for c in t.get("cells", [[0, 0]])) + 1
        out = []
        for chapter, texture, (x0, z0, x1, z1), u, repeat, overlay, *across in paints:
            quads = [t["ground"][b * cols * QUADS + a] for b in range(int(z0 // step), int(z1 // step)) for a in range(int(x0 // step), int(x1 // step))]
            if not quads or any(q != PAVED for q in quads):
                raise ValueError(f"{tile_name}: {texture} over ({x0}, {z0}, {x1}, {z1}) leaves the paving")
            out.append({"chapter": chapter, "texture": texture, "rect": [x0, z0, x1, z1], "u": u, "repeat": repeat}
                       | ({"overlay": True} if overlay else {}) | ({"across": list(across[0])} if across else {}))
        t["paint"] = out


# AI path pieces (decision 15). A port sits at the middle of an edge's low span, a function of its
# seam name alone, so meeting edges agree (port_at). A tile joins the ports on each piece of its low
# ground to one hub by least-cost paths that keep off high ground; an edge between two of the
# landform's PATH_HIGH classes has no port.
PATH_STEP = 4
PATH_NEAR_HIGH = 6.0
PATH_STUB = 400.0


def port_at(land, label):
    """Where a path crosses an edge, 0..1 along its walk, or None. port_at(reverse(n)) is 1 - port_at(n)."""
    a, b, _, p = parse(label)
    if a not in land.PATH_HIGH and b not in land.PATH_HIGH:
        return 0.5
    if a not in land.PATH_HIGH:
        return p / 2
    if b not in land.PATH_HIGH:
        return (1 + p) / 2
    return None


def tile_paths(land, t):
    """The tile's path pieces as polylines [[x, z], ...] in box metres, each from a port to its piece's hub."""
    cells = [tuple(c) for c in t.get("cells", [[0, 0]])]
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
    h = np.array(t["heights"]).reshape(rows * N + 1, cols * N + 1)
    low = h < land.PATH_LOW
    high = np.argwhere(~low)
    jj, ii = np.indices(h.shape)
    near = np.full(h.shape, np.inf) if len(high) == 0 else np.hypot(
        jj[..., None] - high[:, 0], ii[..., None] - high[:, 1]).min(-1) * SPACING
    cost = 1 + np.maximum(0, h - land.PATH_FLOOR) / 8 + PATH_NEAR_HIGH * np.exp(-near / 100)
    walk = [(0, 1), (-1, 0), (0, -1), (1, 0)]
    ports = []
    for cx, cz, k, label in outer_edges(cells, t["edges"]):
        s = port_at(land, label)
        if s is None:
            continue
        x, z = (cx + CORNERS[k][0] + walk[k][0] * s) * CELL, (cz + CORNERS[k][1] + walk[k][1] * s) * CELL
        j, i = int(round(z / SPACING)), int(round(x / SPACING))
        assert low[j, i], (t["name"], label)
        ports.append(((x, z), (j, i)))

    def dijkstra(start):
        dist = np.full(h.shape, np.inf)
        prev = {}
        dist[start] = 0
        todo = [(0.0, start)]
        while todo:
            d, (j, i) = heapq.heappop(todo)
            if d > dist[j, i]:
                continue
            for dj, di in ((0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1)):
                b, a = j + dj, i + di
                if 0 <= b < h.shape[0] and 0 <= a < h.shape[1] and low[b, a]:
                    nd = d + (cost[j, i] + cost[b, a]) / 2 * np.hypot(dj, di)
                    if nd < dist[b, a]:
                        dist[b, a], prev[(b, a)] = nd, (j, i)
                        heapq.heappush(todo, (nd, (b, a)))
        return dist, prev

    dists = [dijkstra(p[1])[0] for p in ports]
    out, left = [], list(range(len(ports)))
    while left:
        piece = [q for q in left if np.isfinite(dists[left[0]][ports[q][1]])]
        left = [q for q in left if q not in piece]
        if len(piece) < 2:
            # A lone port still leads in, to the most open ground within PATH_STUB, so its neighbour's lane joins something.
            reach = dists[piece[0]] <= PATH_STUB
            hub = np.unravel_index(np.argmax(np.where(reach, np.minimum(near, 1e6) + dists[piece[0]] * 1e-3, -1)), h.shape)
        else:
            hub = np.unravel_index(np.argmin(sum(dists[q] for q in piece)), h.shape)
        _, prev = dijkstra(tuple(int(v) for v in hub))
        for q in piece:
            # The tree's samples a whole PATH_STEP from the hub, so spokes sharing a tail share its points.
            chain, at = [], ports[q][1]
            while at != tuple(int(v) for v in hub):
                chain.append(at)
                at = prev[at]
            chain.append(at)
            keep = [c for n, c in enumerate(reversed(chain)) if n % PATH_STEP == 0][::-1]
            pts = [ports[q][0]] + [(c[1] * SPACING, c[0] * SPACING) for c in keep if c != ports[q][1] or c == at]
            out.append([[round(float(x), 1), round(float(z), 1)] for x, z in pts])
    return out


def add_paths(land, tiles):
    """Writes each tile's path pieces as "paths", after generation; heights and seams are untouched."""
    for t in tiles:
        # A tile with no port has no path, and its distance field over a whole multi-cell box costs gigabytes.
        if all(port_at(land, e) is None for e in t["edges"]):
            continue
        paths = tile_paths(land, t)
        if paths:
            t["paths"] = paths


def write(land):
    """Builds the landform's tiles (land.jobs(), tile k seeded SEED + k), adds their objects, paint and paths,
    and writes them to <land.BIOME>.json beside the landform module."""
    tiles = []
    for seed, (name, cells, edges, weight, make) in enumerate(land.jobs(), SEED):
        h, ground = make(seed)
        tiles.append({"name": name} | ({"cells": [list(c) for c in cells]} if cells else {}) | {
            "edges": edges,
            "weight": round(weight, 5),
            "heights": [round(float(y), 1) for y in h.ravel()],
            "ground": ground,
        })
    add_objects(land, tiles)
    add_paint(land, tiles)
    add_paths(land, tiles)
    out = {
        "_about": f"Basic 1 km {land.BIOME} tiles, written by {os.path.basename(land.__file__)}; do not edit by hand.",
        "biome": land.BIOME,
        "cell_metres": CELL,
        "height_samples": N + 1,
        "ground_quads": QUADS,
        "base_seam": land.BASE_SEAM,
        "tiles": tiles,
    }
    path = os.path.join(os.path.dirname(os.path.abspath(land.__file__)), f"{land.BIOME}.json")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, separators=(",", ":"))
        f.write("\n")
    print(f"{len(tiles)} tiles, {os.path.getsize(path)} bytes")
