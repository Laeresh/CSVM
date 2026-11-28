"""Builds the generated desert's basic 1 km tiles into desert.json beside this script.

A tile's four corners are each basin (L) or mesa (H), and an edge whose two corners are both
basin may carry an arroyo across it. An edge's seam is named by its corners in the order the tile
walks its edges (+x, +z, -x, -z, counter-clockwise seen from +y), then "w" for an arroyo, then the
position of the cliff or arroyo crossing it in tenths of the walk (CLIFF_AT, WASH_AT). So "LH3"
climbs onto a mesa 30 % along, and its neighbour, walking the other way, reads "HL7" (reverse).
Every seam name fixes the height along the edge (seam_profile), and each tile's heights are pinned
to those profiles near its edges, so two tiles with the same seam meet exactly. One tile is made for
every assignment of seam names that agrees at the corners, up to rotation, which means any grid of
corners and crossings has a tile for each cell. Basin tiles also carry features inside (INTERIOR),
all-mesa tiles too (MESA_INTERIOR), and cliffs and arroyos wander well off their crossing lines,
so the relief never traces the grid.

Heights are sampled every 32 m (33 x 33 per tile, row-major from -z, then -x), and the ground of
each 64 m quad (0 sand, 1 scrub, 2 rock) is read off them by the rules the prototype used.

A multi-cell tile lists its footprint as "cells", (x, z) cells from its bounding box's low corner.
Its heights and ground cover the whole box, and "edges" holds one seam per outer unit edge
(outer_edges), each pinned like a one-cell tile's. The flat base and the airfield a strike pins, whose
runway, taxiway and apron are paved ground (4), have weight 0; the upper mesas (UPPER), all-mesa boxes
carrying a second tier, are laid over plateaus after the solver's fill.

A corner may also be sea (S), at y = 0. A coast seam names its shore's position like a cliff's:
basin to sea crosses at 5 or 6 tenths from the basin (BEACH_AT), mesa to sea at 5 (SEA_CLIFF_AT).
Its profile is the land under the coast (seam_profile), which coast() then cuts down to the sea:
a coastal plain stepping down to a beach below the basin, a cliff below a mesa, on to a sea floor
SEA_DEPTH below y = 0. A quad wholly under the sea is water (ground 3); the game draws the sea over
every quad that dips below y = 0. The coast tiles come after the base, so the older tiles keep their seeds.
A tile may list "objects", the chapter nodes standing on it by name (OBJECTS).
"""

import itertools
import json
import os
import sys
import zlib

import numpy as np

sys.dont_write_bytecode = True

CELL = 1024.0
N = 32
SPACING = CELL / N
QUADS = 16

BASIN = 120.0
MESA_RISE = 150.0
BASIN_RELIEF = 12.0
ARROYO_DEPTH = 10.0
ARROYO_HALF_WIDTH = 45.0
# How far an arroyo meanders off its curve inside a tile, metres, about, and the length of a bend.
ARROYO_MEANDER = 200.0
ARROYO_BEND = 400.0

# Where a cliff or an arroyo crosses an edge, tenths of the edge's walk. A crossing at the middle
# only drew the mesas as crosses and the arroyos as rectangles on the 1 km lattice.
CLIFF_AT = (3, 5, 7)
WASH_AT = (3, 7)

# The gentle relief everywhere, basin and mesa top: its wavelength, and how far from an edge the
# seam's own relief field hands over to the tile's (relief). A handover within 160 m doubled the
# slope there, which drew a square ring in hill shading.
RELIEF_WAVE = 400.0
RELIEF_BAND = 640.0
# Value noise spreads less between its lattice points, so a lattice lined up with every tile
# would repeat that per tile. Each field shifts its lattice by up to this, within value_noise's slack.
LATTICE_SHIFT = 250.0

# Within BAND_IN of an edge the height is the seam profile, by BAND_OUT the tile's own. The
# profiles are flat for the first BAND_OUT at either end, so two edges agree near their corner.
BAND_IN = 32.0
BAND_OUT = 160.0

# The mesa's cliff: the corner mask crosses this band (0..1), about 160 m wide along an edge.
MESA_LOW = 0.42
MESA_HIGH = 0.58

# The cliff's swing across its cell, in corner mask units, and its wavelength. The 450 m warp alone
# kept a cliff within about 180 m of the line between its crossings, so a chain of two-corner cells
# drew a straight cliff, parallel ones 1 km apart. SWING_STREAM seeds the swing's own generator.
SWING = 1.6
SWING_WAVE = 900.0
SWING_STREAM = 1 << 20

CLIFF_SLOPE = 0.7
MESA_TOP_RISE = 60.0
WASH_SCRUB = 0.4

EROSION_PASSES = 6
TALUS_SLOPE = 1.6
EROSION_RATE = 0.25

# Each edge walks from one corner to the next; corners as (u, v) in tile units.
CORNERS = [(1, 0), (1, 1), (0, 1), (0, 0)]

# Weight per mesa corner count. Mesas crossing seams mix with the features inside basin tiles
# (INTERIOR); their cliffs wander off the corner line, so neither reads as the grid. A plateau turns
# only through one- and three-corner tiles (its outer and inner corners) or a saddle, two mesa
# corners facing across the cell. With the corners rare, plateaus ran as stripes one corner wide and
# stairs of saddles. Saddles are now rare instead, and a heavy all-mesa weight keeps plateaus whole.
WEIGHT_BY_MESA = {0: 3.0, 1: 0.5, 2: 0.9, 3: 0.5, 4: 8.0}
WEIGHT_SADDLE = 0.1
# A coast tile whose land is all mesa: the plateau weight inland would make four shores in five cliffs.
COAST_PLATEAU = 2.0
WASH_WEIGHT = 0.5

# Basin tiles with a feature inside, kept off the edges: (kind, variants, weight per variant).
# With a feature in three of every four plain basin cells, they spread evenly, one a cell. GROUPS
# put three or four buttes in one cell. BASIN_OPEN leaves more cells bare, at the pattern's old total weight.
INTERIOR = [("mesa", 2, 0.55), ("butte", 2, 0.55), ("twin", 2, 0.44), ("ridge", 2, 0.44), ("dunes", 2, 0.44)]
GROUPS = 2
GROUP_WEIGHT = 1.0
BASIN_OPEN = 1.96
# The same for all-mesa tiles, as shares of WEIGHT_BY_MESA[4] with the plain tile's, so a plateau
# takes the share of the map one all-mesa tile would, while its cells differ. Each feature sits
# near its cell's middle, so on broad plateaus they draw a 1 km lattice of dots at any share
# much above 15 %.
MESA_INTERIOR = [("canyon", 2, 0.03), ("sink", 1, 0.03), ("buttes", 2, 0.015), ("caprock", 2, 0.015)]
MESA_PLAIN = 0.85

# How far a feature may reach from the tile's middle, metres: into the seam blend's outer half.
REACH = 420.0

# The flat base, kept for pinning though a strike pins the airfield: 2 x 2 cells, (x, z) from the footprint's low corner, basin seams on
# its eight outer unit edges, a pad of this radius (metres, ragged by about 12 %) easing over
# BASE_EASE into the relief. Weight 0, so the solver places it only where a mission pins it.
BASE_CELLS = [(0, 0), (1, 0), (0, 1), (1, 1)]
BASE_SEAM = "LL"
BASE_EDGES = 8
BASE_PAD = 650.0
BASE_EASE = 220.0

# The airfield a strike pins in the base's place: 3 x 2 cells, basin seams on its ten outer unit
# edges, a level pad over AIRFIELD_PAD (x0, z0, x1, z1 metres from the box's low corner) with a ragged
# rim about AIRFIELD_RAG wide, easing over BASE_EASE to zero before the box's edges. AIRFIELD_PAVED
# lists its paved quads (a0, b0, a1, b1, 64 m quads, ends exclusive): a 1280 x 64 m runway, a taxiway
# and an apron. Paved ground is code 4, where no clutter, stone or plant grows. Weight 0. TUNE.
AIRFIELD_CELLS = [(x, z) for z in range(2) for x in range(3)]
AIRFIELD_PAD = (640.0, 320.0, 2432.0, 1664.0)
AIRFIELD_RAG = 50.0
AIRFIELD_PAVED = [(14, 24, 34, 25), (30, 22, 31, 24), (26, 20, 34, 22)]
PAVED = "4"

# Upper mesas: multi-cell all-mesa tiles carrying a second tier, a union of ragged lobes (mesa_at) at
# one rise, joined across the footprint's inner cell edges so the tier keeps off the 1 km lattice.
# Each variant is (box cells x, z, lobes, lobe radius range, whether the first lobe carries a cap).
# Only rectangles: in an L the relief's seam fields (unit_frame's span) stop short at the concave
# corner, a step along its diagonal. The tier is zero within UPPER_ROOM of the outer edges, so the
# seams stay plain HH. The solver lays them over plateaus after its fill, each turned variant weighed
# against the one-cell all-mesa tiles (TileSolver.Overlay), so the fill's plateaus keep their extent. TUNE.
UPPER = [((2, 1), 3, (110, 160), False), ((2, 1), 2, (120, 170), True),
         ((2, 2), 3, (170, 280), False), ((2, 2), 2, (220, 320), True), ((2, 2), 4, (140, 220), False),
         ((3, 2), 4, (180, 300), False), ((3, 2), 3, (200, 320), True),
         ((2, 1), 4, (100, 150), False), ((2, 1), 3, (110, 160), False),
         ((2, 2), 5, (130, 220), False), ((2, 2), 3, (180, 300), True), ((3, 2), 5, (160, 260), False)]
UPPER_RISE = (80.0, 120.0)
UPPER_ROOM = BAND_OUT + 32.0
# A dozen variants share what seven at 0.3 each took: about one plateau cell in four.
UPPER_WEIGHT = 0.175

# Shore positions, tenths from the land corner. A beach needs room: its profile stays at the basin
# for BAND_OUT from the corner and must reach the sea by the shore, which nearer than 5 makes it rock.
BEACH_AT = (5, 6)
SEA_CLIFF_AT = (5,)
# The sea mask (0 land, 1 sea, 0.5 the shore) where the land starts down: a beach about 350 m
# wide, a sea cliff about 140 m. The beach's top stays below the mask's value BAND_OUT from the corner.
BEACH_TOP = 0.16
SEA_CLIFF_TOP = 0.36
# Inside a coast tile, metres from the sea over which the land rises to its height. TUNE.
BEACH_METRES = 380.0
SEA_CLIFF_METRES = 140.0
# How far in from an edge the cut hands over from the mask to the distance, as the warps fade in.
COAST_BAND = 300.0
# The sea floor, metres below y = 0. The land runs down through sea level at a slant rather than
# meeting it flat, so the water's edge is where the slope crosses y = 0, not a 64 m quad's edge.
SEA_DEPTH = 8.0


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
    """Corners a and b, whether an arroyo crosses, and the crossing's position 0..1 (0.5 if none)."""
    return label[0], label[1], "w" in label, int(label[-1]) / 10 if label[-1].isdigit() else 0.5


def seam_names(a, b):
    """Every seam an edge from corner a to corner b may carry."""
    if a != b and "S" in (a, b):
        land = b if a == "S" else a
        names = [f"{land}S{d}" for d in (BEACH_AT if land == "L" else SEA_CLIFF_AT)]
        return names if a == land else [reverse(n) for n in names]
    if a != b:
        return [f"{a}{b}{d}" for d in CLIFF_AT]
    return {"L": ["LL"] + [f"LLw{d}" for d in WASH_AT], "H": ["HH"], "S": ["SS"]}[a]


def bend(t, p):
    """0..1 onto 0..1, smooth and rising, with p landing on 0.5: moves a crossing from the middle
    to p. Rises for p in 0.29..0.71."""
    return t + (0.5 - p) / (p * (1 - p)) * t * (1 - t)


def seam_profile(label, s):
    """Height and wash along an edge named `label`, at s = 0..1 in the edge's own walk. Depends on
    the name alone, and reads the same from the other side: profile(reverse(n), 1 - s) equals
    profile(n, s), because one of the pair is computed from the other."""
    rev = reverse(label)
    if rev < label:
        return seam_profile(rev, 1 - s)
    a, b, arroyo, p = parse(label)
    if "S" in (a, b):
        # The land under a coast, its land corner's height all along; coast() cuts it to the sea.
        land = b if a == "S" else a
        return np.full_like(s, BASIN + (MESA_RISE if land == "H" else 0.0)), np.zeros_like(s)
    lo = BASIN + (MESA_RISE if a == "H" else 0.0)
    hi = BASIN + (MESA_RISE if b == "H" else 0.0)
    h = lo + (hi - lo) * smoothstep(MESA_LOW, MESA_HIGH, bend(s, p))
    wash = np.zeros_like(s)
    if arroyo:
        wash = 1 - smoothstep(0, ARROYO_HALF_WIDTH / CELL, np.abs(s - p))
        h = h - ARROYO_DEPTH * wash
    return h, wash


def seam_relief(label, s, t):
    """Zero-mean relief about an edge, s along its walk and t metres off it, positive into the
    tile. Both tiles read one field: relief(reverse(n), 1 - s, -t) equals relief(n, s, t)."""
    rev = reverse(label)
    if rev < label:
        return seam_relief(rev, 1 - s, -t)
    # Past the band its weight is zero; the clip keeps the noise lattice small.
    t = np.clip(t, -RELIEF_BAND, RELIEF_BAND)
    rng = np.random.default_rng(zlib.crc32(label.encode()))
    shift = rng.random() * LATTICE_SHIFT
    f = fbm(rng, s * CELL + shift, RELIEF_BAND + t, RELIEF_WAVE, 3) - 0.5
    if rev == label:
        # Read the same from both sides, so the field is symmetric through the edge's middle.
        rng = np.random.default_rng(zlib.crc32(label.encode()))
        shift = rng.random() * LATTICE_SHIFT
        f = (f + fbm(rng, (1 - s) * CELL + shift, RELIEF_BAND - t, RELIEF_WAVE, 3) - 0.5) / np.sqrt(2)
    return f


def relief(rng, outer, x, z, extent=CELL):
    """The gentle relief over the whole tile. Near an edge it is the seam's own field, which the
    neighbour continues, so the seam shows neither berm nor frame; weights keep its spread even."""
    sx, sz = rng.random(2) * LATTICE_SHIFT
    fields, weights, own = [fbm(rng, x + sx, z + sz, RELIEF_WAVE, 3, extent) - 0.5], [], 1.0
    for cx, cz, k, label in outer:
        s, d, span = unit_frame(cx, cz, k, x, z)
        near = (1 - smoothstep(0, RELIEF_BAND, d)) * span
        own = own * (1 - near)
        # Zero along the perpendicular edges, where the corner's other seam takes over.
        weights.append(near * smoothstep(0, RELIEF_BAND, s * CELL) * smoothstep(0, RELIEF_BAND, (1 - s) * CELL))
        fields.append(seam_relief(label, np.clip(s, 0, 1), d))
    weights.insert(0, own)
    total = sum(f * w for f, w in zip(fields, weights))
    return BASIN_RELIEF * 2 * total / np.sqrt(sum(w * w for w in weights) + 1e-3)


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


def pin_edges(h, wash, outer, x, z):
    for cx, cz, k, label in outer:
        s, d, span = unit_frame(cx, cz, k, x, z)
        ph, pw = seam_profile(label, np.clip(s, 0, 1))
        w = (1 - smoothstep(BAND_IN, BAND_OUT, d)) * span
        h = h * (1 - w) + ph * w
        wash = wash * (1 - w) + pw * w
    return h, wash


def erode(h):
    rows, cols = h.shape
    max_step = TALUS_SLOPE * SPACING
    for _ in range(EROSION_PASSES):
        delta = np.zeros_like(h)
        for j in range(1, rows - 1):
            for i in range(1, cols - 1):
                low, low_h = None, h[j, i]
                for dj, di in ((0, -1), (0, 1), (-1, 0), (1, 0)):
                    if h[j + dj, i + di] < low_h:
                        low, low_h = (j + dj, i + di), h[j + dj, i + di]
                step = h[j, i] - low_h
                if low is not None and step > max_step:
                    move = (step - max_step) * 0.5 * EROSION_RATE
                    delta[j, i] -= move
                    delta[low] += move
        h = h + delta
    return h


def outline(rng, theta, radius, rough=0.25):
    """A ragged closed outline: the radius at each angle, from a few random harmonics."""
    r = np.ones_like(theta)
    for k in (2, 3, 5, 8, 13):
        r = r + rough / k ** 0.7 * (rng.random() * 2 - 1) * np.cos(k * theta + rng.random() * 2 * np.pi)
    return radius * r


def mesa_at(rng, x, z, cx, cz, radius, rise, tier, rough=0.25):
    """A flat-topped rock with a cliff about 40 m wide and a talus apron at its foot. With `tier`
    a smaller cap stands on top of it."""
    d = np.hypot(x - cx, z - cz)
    theta = np.arctan2(z - cz, x - cx)
    r = outline(rng, theta, radius, rough)
    top = smoothstep(r + 40, r - 5, d)
    apron = smoothstep(r + 150, r + 25, d)
    h = rise * (0.8 * top + 0.2 * apron)
    if tier:
        cap = outline(rng, theta, radius * 0.55, 0.3)
        h = h + rise * 0.35 * smoothstep(cap + 30, cap - 5, d)
    return h


def interior(rng, x, z, kind):
    """The feature a basin tile carries inside, as height above the basin floor."""
    # Each axis sits 40 to 100 % of the room away from the middle, on a random side: features near
    # the middle lined up 1 km apart across a basin. Turned tiles carry them into every quadrant.
    side = lambda room: CELL / 2 + (1 if rng.random() < 0.5 else -1) * room * (0.4 + 0.6 * rng.random())
    off = lambda reach: (side(max(0.0, REACH - reach)), side(max(0.0, REACH - reach)))
    # Basin features leave room for their cliff and part of their apron; the rest fades in the seam band.
    if kind == "mesa":
        radius = 120 + 50 * rng.random()
        cx, cz = off(radius * 1.3 + 80)
        return mesa_at(rng, x, z, cx, cz, radius, 110 + 60 * rng.random(), True)
    if kind == "butte":
        radius = 70 + 50 * rng.random()
        cx, cz = off(radius * 1.3 + 80)
        return mesa_at(rng, x, z, cx, cz, radius, 70 + 80 * rng.random(), False)
    if kind == "group":
        # Three or four buttes round one point, so features cluster and open ground lies between groups.
        mx, mz = off(330)
        h = np.zeros_like(x)
        for _ in range(3 + int(rng.random() * 2)):
            a, r, radius = rng.random() * 2 * np.pi, 60 + 90 * rng.random(), 50 + 40 * rng.random()
            h = np.maximum(h, mesa_at(rng, x, z, mx + r * np.cos(a), mz + r * np.sin(a), radius, 70 + 80 * rng.random(), False))
        return h
    if kind == "twin":
        a = rng.random() * np.pi
        mx, mz = off(320)
        h = np.zeros_like(x)
        for sign in (-1, 1):
            radius = 60 + 40 * rng.random()
            cx, cz = mx + sign * 110 * np.cos(a), mz + sign * 110 * np.sin(a)
            h = np.maximum(h, mesa_at(rng, x, z, cx, cz, radius, 60 + 70 * rng.random(), False))
        return h
    if kind == "ridge":
        a = rng.random() * np.pi
        half = 150 + 60 * rng.random()
        cx, cz = off(half + 140)
        d, _ = segment_distance(x, z, cx - half * np.cos(a), cz - half * np.sin(a), cx + half * np.cos(a), cz + half * np.sin(a))
        d = d + 60 * (fbm(rng, x, z, 200, 2) - 0.5)
        return (40 + 30 * rng.random()) * smoothstep(160, 0, d) ** 1.5
    if kind == "dunes":
        # A field with a ragged edge of its own, so it never ends on the seam band's straight line.
        a = rng.random() * np.pi
        along = x * np.cos(a) + z * np.sin(a) + 120 * fbm(rng, x, z, 350, 2)
        crest = (0.5 + 0.5 * np.sin(along / 180 * 2 * np.pi)) ** 2
        cx, cz = off(310)
        d = np.hypot(x - cx, z - cz)
        r = outline(rng, np.arctan2(z - cz, x - cx), 170, 0.35)
        return 10 * crest * smoothstep(r + 80, r - 80, d)
    # All-mesa tiles, as height above or below the plateau.
    if kind == "canyon":
        # A winding box canyon, both heads inside the tile so the plateau's seams stay whole.
        a, half = rng.random() * np.pi, 220 + 60 * rng.random()
        cx, cz = off(half + 100)
        ax, az = cx - half * np.cos(a), cz - half * np.sin(a)
        bx, bz = cx + half * np.cos(a), cz + half * np.sin(a)
        bow = (rng.random() - 0.5) * 500
        c = (cx - bow * np.sin(a), cz + bow * np.cos(a))
        wx = x + 120 * (fbm(rng, x, z, 220, 2) - 0.5)
        wz = z + 120 * (fbm(rng, x, z, 220, 2) - 0.5)
        d, _ = curve_distance(wx, wz, (ax, az), c, (bx, bz))
        width = 45 + 35 * rng.random()
        floor = 0.75 * smoothstep(width + 40, width - 5, d)
        return -MESA_RISE * (0.55 + 0.15 * rng.random()) * floor
    if kind == "sink":
        # A sunken hollow with a ragged rim, its floor partway down to the basin.
        radius = 120 + 60 * rng.random()
        cx, cz = off(radius * 1.3 + 120)
        return -mesa_at(rng, x, z, cx, cz, radius, 80 + 30 * rng.random(), False, 0.35)
    if kind == "buttes":
        h = np.zeros_like(x)
        for _ in range(2 + int(rng.random() * 2)):
            radius = 45 + 45 * rng.random()
            cx, cz = off(radius * 1.3 + 150)
            h = np.maximum(h, mesa_at(rng, x, z, cx, cz, radius, 30 + 40 * rng.random(), False))
        return h
    if kind == "caprock":
        radius = 230 + 80 * rng.random()
        cx, cz = off(radius + 60)
        return mesa_at(rng, x, z, cx, cz, radius, 30 + 20 * rng.random(), False, 0.4)
    return np.zeros_like(x)


def build(edges, seed, kind=None):
    rng = np.random.default_rng(seed)
    idx = np.arange(N + 1) * SPACING
    x, z = np.meshgrid(idx, idx)
    u, v = x / CELL, z / CELL
    seams = [parse(e) for e in edges]
    corners = [s[0] for s in seams]
    edge_metres = np.minimum.reduce([u, 1 - u, v, 1 - v]) * CELL
    # Fades only the warps, which must leave each crossing where its seam puts it. Relief is not
    # faded: that drew a square frame 300 m in from every edge.
    inner = smoothstep(BAND_IN, 300, edge_metres)

    hc = {c: mesa_share(corners, k) for k, c in enumerate(CORNERS)}
    # Each edge's cliff crosses at its seam's position: u and v are bent so the corner mask passes
    # 0.5 there, the bend sliding between opposite edges' positions.
    p = [s[3] if {s[0], s[1]} == {"L", "H"} else 0.5 for s in seams]
    bu = bend(u, p[3] + (1 - p[1] - p[3]) * v)
    bv = bend(v, 1 - p[2] + (p[0] - 1 + p[2]) * u)
    # The corner mask is read at warped positions, so the cliff wanders up to about 250 m off the
    # line the corners alone draw, without raising islands in an all-basin tile.
    nu = 1.2 * (fbm(rng, x, z, 450, 3) - 0.5) * inner
    nv = 1.2 * (fbm(rng, x, z, 450, 3) - 0.5) * inner
    # A swing across the whole cell, from a stream of its own so the draws after it keep their values.
    # The sea mask (coast) keeps the plain warp: swung, it packed a fifth of the beach quads into rock.
    swing = np.random.default_rng(seed + SWING_STREAM)
    su, sv = swing.random(2) * LATTICE_SHIFT
    mu = nu + SWING * (value_noise(swing, x + su, SWING_WAVE, z + sv) - 0.5) * inner
    mv = nv + SWING * (value_noise(swing, x + su, SWING_WAVE, z + sv) - 0.5) * inner
    wu, wv = np.clip(bu + mu, 0, 1), np.clip(bv + mv, 0, 1)
    mask = corner_mask(hc, wu, wv)
    rag = 0.3 * (fbm(rng, x, z, 200, 2) - 0.5) * inner * 4
    mask = mask + rag * mask * (1 - mask)
    mesa = smoothstep(MESA_LOW, MESA_HIGH, mask)
    h = BASIN + mesa * MESA_RISE
    if kind:
        h = h + interior(rng, x, z, kind)

    # Arroyos leave each crossed edge at a slant, then curve to a meeting point well off the middle
    # through warped positions, so they meander; a lone one dies out. Straight from the edge
    # midpoints, they drew rectangles along the tile mid-lines.
    meet = ((0.5 + 0.5 * (rng.random() - 0.5)) * CELL, (0.5 + 0.5 * (rng.random() - 0.5)) * CELL)
    fade = smoothstep(BAND_IN, BAND_OUT + 100, edge_metres)
    meander = ARROYO_MEANDER / 0.15
    # Bends shorter than about 400 m break into beads on the 32 m samples.
    wx = x + meander * (fbm(rng, x, z, ARROYO_BEND, 2) - 0.5) * fade
    wz = z + meander * (fbm(rng, x, z, ARROYO_BEND, 2) - 0.5) * fade
    crossed = [k for k in range(4) if seams[k][2]]
    channel = np.zeros_like(h)
    for k in crossed:
        s = seams[k][3]
        start = [(1, s), (1 - s, 1), (0, 1 - s), (s, 0)][k]
        inward = [(-1, 0), (0, -1), (1, 0), (0, 1)][k]
        reach = 0.12 + 0.13 * rng.random()
        side = 0.5 * (rng.random() - 0.5)
        pull = (start[0] + inward[0] * reach + inward[1] * side, start[1] + inward[1] * reach + inward[0] * side)
        d, t = curve_distance(wx, wz, (start[0] * CELL, start[1] * CELL), (pull[0] * CELL, pull[1] * CELL), meet)
        c = 1 - smoothstep(0, ARROYO_HALF_WIDTH, d)
        if len(crossed) == 1:
            c = c * (1 - smoothstep(0.4, 0.9, t))
        channel = np.maximum(channel, c)
    wash = channel * (1 - mesa)
    h = h - ARROYO_DEPTH * wash

    # The seam profiles pin the landforms; the relief, already shared across each seam, rides on top.
    outer = outer_edges([(0, 0)], edges)
    h, wash = pin_edges(h, wash, outer, x, z)
    r = relief(rng, outer, x, z)
    h, wash = pin_edges(erode(h + r) - r, wash, outer, x, z)
    h = h + r
    if "S" in corners:
        h = coast(h, seams, corners, x, z, nu, nv, rag)
    return edges, h, wash


def mesa_share(corners, k):
    """Corner k's value in the corner mask: 1 for a mesa. A sea corner takes its land neighbours'
    mean, so a mesa runs out to its cliff coast and a basin to its beach."""
    if corners[k] != "S":
        return 1.0 if corners[k] == "H" else 0.0
    land = [corners[j] == "H" for j in ((k - 1) % 4, (k + 1) % 4) if corners[j] != "S"]
    return sum(land) / len(land) if land else 0.0


def corner_mask(values, wu, wv):
    """The corners' values, bilinear at warped tile positions wu, wv."""
    return (values[(0, 0)] * (1 - wu) * (1 - wv) + values[(1, 0)] * wu * (1 - wv)
            + values[(1, 1)] * wu * wv + values[(0, 1)] * (1 - wu) * wv)


def coast(h, seams, corners, x, z, nu, nv, rag):
    """Land heights h cut down to the sea. The sea mask is the sea corners' share, bent to pass its
    shore (0.5) at each coast seam's position and warped as the corner mask is. Land at mesa height
    drops in a cliff; at the basin it steps down to a beach. Near an edge the cut follows the mask,
    unwarped there, so it depends on the seam alone; inside, the distance to the sea, since the
    warp packed the mask's beach band as steep as rock."""
    u, v = x / CELL, z / CELL
    p = [s[3] if (s[0] == "S") != (s[1] == "S") else 0.5 for s in seams]
    bu = bend(u, p[3] + (1 - p[1] - p[3]) * v)
    bv = bend(v, 1 - p[2] + (p[0] - 1 + p[2]) * u)
    sea = corner_mask({c: float(corners[k] == "S") for k, c in enumerate(CORNERS)},
                      np.clip(bu + nu, 0, 1), np.clip(bv + nv, 0, 1))
    sea = sea + rag * sea * (1 - sea)
    cliff = smoothstep(BASIN + 40, BASIN + MESA_RISE - 40, h)
    by_mask = (1 - cliff) * smoothstep(0.5, BEACH_TOP, sea) + cliff * smoothstep(0.5, SEA_CLIFF_TOP, sea)
    # The warps can raise a pond of sea inland, a pit to sea level; only sea joined to a sea corner counts.
    wet = joined(sea >= 0.5, [(N * (c[1]), N * c[0]) for k, c in enumerate(CORNERS) if corners[k] == "S"])
    by_mask = np.where((sea >= 0.5) & ~wet, 1.0, by_mask)
    if wet.any():
        # Metres to the nearest sea sample, less half a sample for the shore between.
        d = np.hypot(x[..., None] - x[wet], z[..., None] - z[wet]).min(-1) - SPACING / 2
    else:
        d = np.full_like(x, np.inf)
    by_distance = (1 - cliff) * smoothstep(0, BEACH_METRES, d) + cliff * smoothstep(0, SEA_CLIFF_METRES, d)
    edge = np.maximum.reduce([1 - smoothstep(BAND_IN, COAST_BAND, edge_frame(k, u, v)[1]) for k in range(4)])
    return (h + SEA_DEPTH) * (by_mask * edge + by_distance * (1 - edge)) - SEA_DEPTH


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


def base_pad(rng, x, z):
    """The base's pad (BASE_CELLS): hard flat sand about 1.3 km across in the footprint's middle."""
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


def build_base(seed, cells=BASE_CELLS, pad_at=base_pad):
    """A flat pad a strike pins over `cells`, pad_at's 1 on the level ground, easing out into the
    basin's gentle relief, which meets every outer seam."""
    rng = np.random.default_rng(seed)
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
    x, z = np.meshgrid(np.arange(cols * N + 1) * SPACING, np.arange(rows * N + 1) * SPACING)
    sides = sum((cx + dx, cz + dz) not in cells for cx, cz in cells for dx, dz in ((1, 0), (0, 1), (-1, 0), (0, -1)))
    outer = outer_edges(cells, [BASE_SEAM] * sides)
    pad = pad_at(rng, x, z)
    # The relief must reach the box's edges whole, or a seam would not meet its neighbour.
    assert pad[0].max() == pad[-1].max() == pad[:, 0].max() == pad[:, -1].max() == 0
    h, wash = pin_edges(np.full_like(x, BASIN), np.zeros_like(x), outer, x, z)
    r = relief(rng, outer, x, z, max(cols, rows) * CELL) * (1 - pad)
    h, wash = pin_edges(erode(h + r) - r, wash, outer, x, z)
    return h + r, wash


def build_upper(seed, size, lobes, radii, cap):
    """An all-mesa box of `size` cells carrying an upper mesa (UPPER): each lobe after the first
    overlaps an earlier one, and a lobe whose apron would reach UPPER_ROOM of an edge is drawn again."""
    rng = np.random.default_rng(seed)
    cols, rows = size
    cells = [(cx, cz) for cz in range(rows) for cx in range(cols)]
    x, z = np.meshgrid(np.arange(cols * N + 1) * SPACING, np.arange(rows * N + 1) * SPACING)
    room = np.minimum.reduce([x, z, cols * CELL - x, rows * CELL - z]) < UPPER_ROOM
    rise = UPPER_RISE[0] + (UPPER_RISE[1] - UPPER_RISE[0]) * rng.random()
    # The tier must cross an inner cell edge, or it is one more feature at a cell's middle; one that
    # does not is drawn again whole, since a first lobe started on an edge sat its tiers on the lattice.
    for _ in range(100):
        up, centres = np.zeros_like(x), []
        for k in range(lobes):
            for _ in range(200):
                radius = radii[0] + (radii[1] - radii[0]) * rng.random()
                if centres:
                    ax, az, ar = centres[int(rng.random() * len(centres))]
                    a, reach = rng.random() * 2 * np.pi, (0.5 + 0.4 * rng.random()) * (ar + radius)
                    cx, cz = ax + reach * np.cos(a), az + reach * np.sin(a)
                else:
                    cx, cz = rng.random() * cols * CELL, rng.random() * rows * CELL
                lobe = mesa_at(rng, x, z, cx, cz, radius, rise, cap and k == 0, 0.3)
                if lobe[room].max() == 0:
                    up = np.maximum(up, lobe)
                    centres.append((cx, cz, radius))
                    break
        top = up > rise / 2
        if any(top[:, i * N].any() for i in range(1, cols)) or any(top[j * N].any() for j in range(1, rows)):
            break
    else:
        raise ValueError(f"upper mesa {seed}: no tier crosses an inner cell edge")
    outer = outer_edges(cells, ["HH"] * (2 * (cols + rows)))
    h, wash = pin_edges(BASIN + MESA_RISE + up, np.zeros_like(x), outer, x, z)
    r = relief(rng, outer, x, z, max(cols, rows) * CELL)
    h, wash = pin_edges(erode(h + r) - r, wash, outer, x, z)
    return cells, h + r, wash


def ground(h, wash):
    out = []
    for b in range((h.shape[0] - 1) // 2):
        for a in range((h.shape[1] - 1) // 2):
            q = h[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2]
            slope = (q.max() - q.min()) / (2 * SPACING)
            mean = q.mean()
            w = wash[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2].mean()
            out.append("3" if q.max() < 0 else "2" if slope > CLIFF_SLOPE
                       else "1" if mean > BASIN + MESA_TOP_RISE or w > WASH_SCRUB else "0")
    return "".join(out)


def rotation_key(items):
    return min(tuple(items[(k + r) % 4] for k in range(4)) for r in range(4))


def canonical_patterns():
    """Every four seam names that agree at their corners, one per rotation class."""
    seen, out = set(), []
    for bits in range(16):
        corners = ["H" if bits >> k & 1 else "L" for k in range(4)]
        choices = [seam_names(corners[k], corners[(k + 1) % 4]) for k in range(4)]
        for edges in np.array(np.meshgrid(*choices, indexing="ij")).reshape(4, -1).T.tolist():
            key = rotation_key(edges)
            if key not in seen:
                seen.add(key)
                out.append(edges)
    return out


# What stands on a tile, by tile name: (kind, name, x, z, heading, radius[, chapter]). A "node" is a node of
# the chapter named (the borrowed chapter, C2, when none is) copied by its name at load; a tile stores the
# name, never its geometry.
# x and z are metres from the tile box's low corner, heading is degrees from +x toward +z (the way a
# tile turns), and radius is the ground the object covers, which strike targets keep clear of.
# The base is a small airfield outpost round the pad's middle; two basin tiles carry a homestead.
OBJECTS = {
    "base-flat": [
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
    ],
    # The airfield's hangars line the apron's south side under a row of lamps, C2's two big sound stages
    # beside C1's airport hangars; C1's control tower and water tower stand past the apron's east end,
    # C2's radio masts beyond them, and C1's fuel depot well south-west, clear of the runway. TUNE.
    "airfield": [
        ("node", "filmbuild08.flt", 1720.0, 1210.0, 0.0, 60.0),
        ("node", "filmbuild08.flt", 1800.0, 1210.0, 0.0, 60.0),
        ("node", "aphngr02.flt", 1890.0, 1240.0, 0.0, 34.0, "C1"),
        ("node", "aphngr01.flt", 1960.0, 1245.0, 0.0, 18.0, "C1"),
        ("node", "apbuild01.flt", 2005.0, 1248.0, 0.0, 12.0, "C1"),
        ("node", "apbuild01.flt", 2035.0, 1248.0, 0.0, 12.0, "C1"),
        ("node", "aphngr02.flt", 2100.0, 1240.0, 0.0, 34.0, "C1"),
        ("node", "ap_radiotwr", 2230.0, 1330.0, 0.0, 8.0, "C1"),
        ("node", "ap_h2otwr.flt", 2280.0, 1220.0, 0.0, 6.0, "C1"),
        ("node", "radiofarm", 2330.0, 1400.0, 0.0, 50.0),
        ("node", "fuel_station.flt", 1000.0, 640.0, 0.0, 150.0, "C1"),
        ("node", "fuel_truck01", 1600.0, 1300.0, 90.0, 10.0, "C1"),
    ] + [("node", "ap_lightpole.flt", 1696.0 + 64.0 * k, 1271.0, 0.0, 2.0, "C1") for k in range(8)],
    "LL-LL-LL-LL-butte1": [
        ("node", "resbuild06.flt", 224.0, 290.0, 30.0, 12.0),
        ("node", "grass_hut3.flt", 270.0, 250.0, 120.0, 14.0),
        ("node", "apbuild03.flt", 190.0, 250.0, 30.0, 8.0),
    ],
    "LL-LL-LL-LL-ridge2": [
        ("node", "resbuild11.flt", 384.0, 740.0, 200.0, 12.0),
        ("node", "grass_hut2.flt", 420.0, 775.0, 110.0, 8.0),
    ],
}


def add_objects(tiles):
    """Writes OBJECTS into their tiles as "objects", after checking each stands in its box on open ground:
    no rock or paving under it and no more than a 10 % rise across its radius."""
    by_name = {t["name"]: t for t in tiles}
    for tile_name, objects in OBJECTS.items():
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
            if not (0 <= x <= cols * CELL and 0 <= z <= rows * CELL) or quad in ("2", PAVED) or near.max() - near.min() > 0.2 * radius:
                raise ValueError(f"{tile_name}: {name} at ({x}, {z}) is off its box, on rock or on a slope")
            out.append({"kind": kind, "name": name, "x": x, "z": z, "heading": heading, "radius": radius}
                       | ({"chapter": chapter[0]} if chapter else {}))
        t["objects"] = out


# The textures laid over a tile's paved quads, by tile name, in draw order: (chapter, texture, (x0, z0, x1, z1),
# u axis, repeat metres, overlay). The UVs run from the rectangle's low corner in the tile's own frame, so the
# markings turn with the tile; a tile stores texture names, never pixels. The airfield is painted as C1 lays its
# own: tarmac01 (a 64 m runway, dashed centre line, one repeat across) with tarmac_lines thresholds and
# tarmac_skid01 touchdown marks, tarmac_road01 (a yellow-lined taxiway), tarmac06 apron under tarmac_planespot.
# An optional last field is the span of v the rectangle's width takes. tarmac01 carries a 5 m sand verge on each
# side (rows 0..10 of 128), which crossed the taxiway's mouth, so the runway takes only the tarmac between them.
AIRFIELD_RUNWAY_ACROSS = (11.0 / 128.0, 117.0 / 128.0)
PAINT = {
    "airfield": [
        ("C1", "tarmac01", (960.0, 1536.0, 2112.0, 1600.0), "x", 64.0, False, AIRFIELD_RUNWAY_ACROSS),
        ("C1", "tarmac_lines", (896.0, 1536.0, 960.0, 1600.0), "z", 64.0, False),
        ("C1", "tarmac_lines", (2112.0, 1536.0, 2176.0, 1600.0), "z", 64.0, False),
        ("C1", "tarmac_skid01", (960.0, 1536.0, 1216.0, 1600.0), "z", 64.0, True),
        ("C1", "tarmac_skid01", (1856.0, 1536.0, 2112.0, 1600.0), "z", 64.0, True),
        ("C1", "tarmac_road01", (1920.0, 1408.0, 1984.0, 1536.0), "z", 64.0, False),
        ("C1", "tarmac06", (1664.0, 1280.0, 2176.0, 1408.0), "x", 64.0, False),
        ("C1", "tarmac_planespot", (1664.0, 1280.0, 2176.0, 1408.0), "x", 128.0, True),
    ],
}


def add_paint(tiles):
    """Writes PAINT into its tiles as "paint", after checking each rectangle lies on paved quads only."""
    by_name = {t["name"]: t for t in tiles}
    step = CELL / QUADS
    for tile_name, paints in PAINT.items():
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
# ground to one hub by least-cost paths that keep off high ground; an all-mesa edge has no port.
PATH_LOW = BASIN + 50.0
PATH_STEP = 4
PATH_NEAR_HIGH = 6.0
PATH_STUB = 400.0


def port_at(label):
    """Where a path crosses an edge, 0..1 along its walk, or None. port_at(reverse(n)) is 1 - port_at(n)."""
    a, b, _, p = parse(label)
    if a != "H" and b != "H":
        return 0.5
    if a != "H":
        return p / 2
    if b != "H":
        return (1 + p) / 2
    return None


def tile_paths(t):
    """The tile's path pieces as polylines [[x, z], ...] in box metres, each from a port to its piece's hub."""
    import heapq
    cells = [tuple(c) for c in t.get("cells", [[0, 0]])]
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
    h = np.array(t["heights"]).reshape(rows * N + 1, cols * N + 1)
    low = h < PATH_LOW
    high = np.argwhere(~low)
    jj, ii = np.indices(h.shape)
    near = np.full(h.shape, np.inf) if len(high) == 0 else np.hypot(
        jj[..., None] - high[:, 0], ii[..., None] - high[:, 1]).min(-1) * SPACING
    cost = 1 + np.maximum(0, h - BASIN) / 8 + PATH_NEAR_HIGH * np.exp(-near / 100)
    corner = [(1, 0), (1, 1), (0, 1), (0, 0)]
    walk = [(0, 1), (-1, 0), (0, -1), (1, 0)]
    ports = []
    for cx, cz, k, label in outer_edges(cells, t["edges"]):
        s = port_at(label)
        if s is None:
            continue
        x, z = (cx + corner[k][0] + walk[k][0] * s) * CELL, (cz + corner[k][1] + walk[k][1] * s) * CELL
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


def add_paths(tiles):
    """Writes each tile's path pieces as "paths", after generation; heights and seams are untouched."""
    for t in tiles:
        # An all-mesa tile has no port, and its distance field over a whole multi-cell box costs gigabytes.
        if all(port_at(e) is None for e in t["edges"]):
            continue
        paths = tile_paths(t)
        if paths:
            t["paths"] = paths


def coast_patterns():
    """canonical_patterns over corners that may be sea, those with a sea corner."""
    seen, out = set(), []
    for corners in itertools.product("LHS", repeat=4):
        if "S" not in corners:
            continue
        choices = [seam_names(corners[k], corners[(k + 1) % 4]) for k in range(4)]
        for edges in itertools.product(*choices):
            key = rotation_key(edges)
            if key not in seen:
                seen.add(key)
                out.append(list(edges))
    return out


def class_weight(corners):
    """WEIGHT_BY_MESA by the land corners' mesa count, all-mesa land as a plateau (COAST_PLATEAU
    beside the sea), or WEIGHT_SADDLE where two mesa corners face across the cell."""
    land = [c for c in corners if c != "S"]
    mesas = land.count("H")
    if mesas == 2 and (corners[0] == corners[2] == "H" or corners[1] == corners[3] == "H"):
        return WEIGHT_SADDLE
    if mesas and mesas == len(land) < 4:
        return COAST_PLATEAU
    return WEIGHT_BY_MESA[4 if mesas == len(land) else mesas]


def coast_jobs():
    """The coast tiles and their weights, shared among their shore and crossing positions."""
    patterns = coast_patterns()
    coarse = lambda edges: rotation_key([e.rstrip("0123456789") for e in edges])
    shares = {}
    for edges in patterns:
        shares[coarse(edges)] = shares.get(coarse(edges), 0) + 1
    jobs = []
    for edges in patterns:
        # The game lays the sea corners, so a weight only sets a coast's land corners: by WEIGHT_BY_MESA,
        # all-mesa land as a plateau, so a lone basin or mesa corner on a coast is as rare as inland.
        weight = class_weight([e[0] for e in edges])
        weight *= WASH_WEIGHT if any("w" in e for e in edges) else 1.0
        jobs.append((edges, weight / shares[coarse(edges)]))
    return jobs


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    patterns = canonical_patterns()
    # The weight of a corner and arroyo pattern is shared among its crossing positions, so adding
    # positions keeps the old balance of basin, mesa and arroyo.
    coarse = lambda edges: rotation_key([e.rstrip("0123456789") for e in edges])
    shares = {}
    for edges in patterns:
        shares[coarse(edges)] = shares.get(coarse(edges), 0) + 1
    jobs = []
    for edges in patterns:
        mesas = sum(e[0] == "H" for e in edges)
        if mesas == 4:
            jobs.append((edges, None, MESA_PLAIN * WEIGHT_BY_MESA[4]))
            for kind, variants, each in MESA_INTERIOR:
                jobs += [(edges, f"{kind}{v + 1}", each * WEIGHT_BY_MESA[4]) for v in range(variants)]
            continue
        washed = any("w" in e for e in edges)
        weight = class_weight([e[0] for e in edges]) * (WASH_WEIGHT if washed else 1.0) / shares[coarse(edges)]
        jobs.append((edges, None, weight + (BASIN_OPEN if mesas == 0 and not washed else 0.0)))
        if mesas == 0 and not washed:
            for kind, variants, each in INTERIOR:
                jobs += [(edges, f"{kind}{v + 1}", each) for v in range(variants)]
    tiles = []
    for seed, (edges, kind, weight) in enumerate(jobs):
        edges, h, wash = build(edges, 100 + seed, kind and kind.rstrip("0123456789"))
        tiles.append({
            "name": "-".join(edges) + (f"-{kind}" if kind else ""),
            "edges": edges,
            "weight": round(weight, 5),
            "heights": [round(float(y), 1) for y in h.ravel()],
            "ground": ground(h, wash),
        })
    # The base comes last, so the basic tiles keep their seeds and the solver its old worlds.
    h, wash = build_base(100 + len(jobs))
    tiles.append({
        "name": "base-flat",
        "cells": [list(c) for c in BASE_CELLS],
        "edges": [BASE_SEAM] * BASE_EDGES,
        "weight": 0.0,
        "heights": [round(float(y), 1) for y in h.ravel()],
        "ground": ground(h, wash),
    })
    coast = coast_jobs()
    for seed, (edges, weight) in enumerate(coast, start=101 + len(jobs)):
        edges, h, wash = build(edges, seed)
        tiles.append({
            "name": "-".join(edges),
            "edges": edges,
            "weight": round(weight, 5),
            "heights": [round(float(y), 1) for y in h.ravel()],
            "ground": ground(h, wash),
        })
    # The basin groups come last, so every older tile keeps its seed.
    for v in range(GROUPS):
        edges, h, wash = build(["LL"] * 4, 101 + len(jobs) + len(coast) + v, "group")
        tiles.append({
            "name": f"LL-LL-LL-LL-group{v + 1}",
            "edges": edges,
            "weight": GROUP_WEIGHT,
            "heights": [round(float(y), 1) for y in h.ravel()],
            "ground": ground(h, wash),
        })
    # The airfield comes last, so every older tile keeps its seed.
    h, wash = build_base(101 + len(jobs) + len(coast) + GROUPS, AIRFIELD_CELLS, airfield_pad)
    cols = max(c[0] for c in AIRFIELD_CELLS) + 1
    paved = list(ground(h, wash))
    for a0, b0, a1, b1 in AIRFIELD_PAVED:
        for b in range(b0, b1):
            for a in range(a0, a1):
                assert np.ptp(h[2 * b:2 * b + 3, 2 * a:2 * a + 3]) == 0, (a, b)
                paved[b * cols * QUADS + a] = PAVED
    tiles.append({
        "name": "airfield",
        "cells": [list(c) for c in AIRFIELD_CELLS],
        "edges": [BASE_SEAM] * 10,
        "weight": 0.0,
        "heights": [round(float(y), 1) for y in h.ravel()],
        "ground": "".join(paved),
    })
    # The upper mesas come last, so every older tile keeps its seed.
    for v, (size, lobes, radii, cap) in enumerate(UPPER):
        cells, h, wash = build_upper(102 + len(jobs) + len(coast) + GROUPS + v, size, lobes, radii, cap)
        tiles.append({
            "name": f"upper-{size[0]}x{size[1]}-{v + 1}",
            "cells": [list(c) for c in cells],
            "edges": ["HH"] * (2 * (size[0] + size[1])),
            "weight": UPPER_WEIGHT,
            "heights": [round(float(y), 1) for y in h.ravel()],
            "ground": ground(h, wash),
        })
    add_objects(tiles)
    add_paint(tiles)
    add_paths(tiles)
    out = {
        "_about": "Basic 1 km desert tiles, written by desert_tiles.py; do not edit by hand.",
        "biome": "desert",
        "cell_metres": CELL,
        "height_samples": N + 1,
        "ground_quads": QUADS,
        "base_seam": "LL",
        "tiles": tiles,
    }
    with open(os.path.join(here, "desert.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, separators=(",", ":"))
        f.write("\n")
    print(f"{len(tiles)} tiles, {os.path.getsize(os.path.join(here, 'desert.json'))} bytes")


if __name__ == "__main__":
    main()
