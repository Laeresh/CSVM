"""The generated desert's landforms, the landform module tile_core writes desert.json from:
python desert_tiles.py. tile_core's docstring holds the tile format and what a landform module provides.

A tile's four corners are each basin (L) or mesa (H), and an edge whose two corners are both basin may
carry an arroyo across it, flagged "w". A cliff or an arroyo crosses its edge at a position in tenths of
the walk (CLIFF_AT, WASH_AT), so "LH3" climbs onto a mesa 30 % along, and its neighbour, walking the other
way, reads "HL7". Basin tiles also carry features inside (INTERIOR), all-mesa tiles too (MESA_INTERIOR),
and cliffs and arroyos wander well off their crossing lines, so the relief never traces the grid.

The ground of each 64 m quad (sand, scrub, rock or water) is read off the heights by the rules the
prototype used (ground). The flat base and the airfield a strike pins, whose runway, taxiway and apron are
paved ground, have weight 0; the upper mesas (UPPER), all-mesa boxes carrying a second tier, are laid over
plateaus after the solver's fill.

A corner may also be sea (S), at y = 0. A coast seam names its shore's position like a cliff's:
basin to sea crosses at 5 or 6 tenths from the basin (BEACH_AT), mesa to sea at 5 (SEA_CLIFF_AT).
Its profile is the land under the coast (seam_profile), which coast() then cuts down to the sea:
a coastal plain stepping down to a beach below the basin, a cliff below a mesa, on to a sea floor
SEA_DEPTH below y = 0. A quad wholly under the sea is water; the game draws the sea over every quad
that dips below y = 0. The coast tiles come after the base, so the older tiles keep their seeds.
A tile may list "objects", the chapter nodes standing on it by name (OBJECTS).
"""

import itertools
import sys
from functools import partial

import numpy as np

sys.dont_write_bytecode = True
# After the flag, so no __pycache__ lands beside the tiles.
from tile_core import (BAND_IN, BAND_OUT, CELL, CORNERS, LATTICE_SHIFT, N, PAVED, QUADS, ROCK, SAND,  # noqa: E402
                       SCRUB, SPACING, WATER, bend, coarse, corner_mask, curve_distance, edge_frame, fbm,
                       joined, load_profile, outer_edges, outline, parse, patterns, reverse, segment_distance,
                       settle, shares, smoothstep, value_noise, write)

# This module is the landform tile_core reads.
LAND = sys.modules[__name__]
BIOME = "desert"
PROFILE = load_profile(BIOME)

BASIN = 120.0
MESA_RISE = 150.0
ARROYO_DEPTH = 10.0
ARROYO_HALF_WIDTH = 45.0
# How far an arroyo meanders off its curve inside a tile, metres, about, and the length of a bend.
ARROYO_MEANDER = 200.0
ARROYO_BEND = 400.0

# Where a cliff or an arroyo crosses an edge, tenths of the edge's walk. A crossing at the middle
# only drew the mesas as crosses and the arroyos as rectangles on the 1 km lattice.
CLIFF_AT = (3, 5, 7)
WASH_AT = (3, 7)

# The gentle relief everywhere, basin and mesa top: its height and wavelength.
RELIEF_HEIGHT = 12.0
RELIEF_WAVE = 400.0

# The mesa's cliff: the corner mask crosses this band (0..1), about 160 m wide along an edge.
MESA_LOW = 0.42
MESA_HIGH = 0.58

# The cliff's swing across its cell, in corner mask units, and its wavelength. The 450 m warp alone
# kept a cliff within about 180 m of the line between its crossings, so a chain of two-corner cells
# drew a straight cliff, parallel ones 1 km apart. SWING_STREAM seeds the swing's own generator.
SWING = 1.6
SWING_WAVE = 900.0
SWING_STREAM = 1 << 20

# The rock rule, the profile's rock_slope, which the game's hills tip ground past too.
CLIFF_SLOPE = PROFILE["rock_slope"]
MESA_TOP_RISE = 60.0
WASH_SCRUB = 0.4

EROSION_PASSES = 6
TALUS_SLOPE = 1.6
EROSION_RATE = 0.25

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
# and an apron. Paved ground is where no clutter, stone or plant grows. Weight 0. TUNE.
AIRFIELD_CELLS = [(x, z) for z in range(2) for x in range(3)]
AIRFIELD_PAD = (640.0, 320.0, 2432.0, 1664.0)
AIRFIELD_RAG = 50.0
AIRFIELD_PAVED = [(14, 24, 34, 25), (30, 22, 31, 24), (26, 20, 34, 22)]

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

# Paths keep off the mesas: no port on an all-mesa edge, and none climbs to 50 m above the basin.
PATH_HIGH = "H"
PATH_LOW = BASIN + 50.0
PATH_FLOOR = BASIN


def seam_names(a, b):
    """Every seam an edge from corner a to corner b may carry."""
    if a != b and "S" in (a, b):
        land = b if a == "S" else a
        names = [f"{land}S{d}" for d in (BEACH_AT if land == "L" else SEA_CLIFF_AT)]
        return names if a == land else [reverse(n) for n in names]
    if a != b:
        return [f"{a}{b}{d}" for d in CLIFF_AT]
    return {"L": ["LL"] + [f"LLw{d}" for d in WASH_AT], "H": ["HH"], "S": ["SS"]}[a]


def seam_profile(label, s):
    """Height and wash along an edge named `label`, at s = 0..1 in the edge's own walk; tile_core.profile
    reads the other name of the pair from this one."""
    a, b, flags, p = parse(label)
    if "S" in (a, b):
        # The land under a coast, its land corner's height all along; coast() cuts it to the sea.
        land = b if a == "S" else a
        return np.full_like(s, BASIN + (MESA_RISE if land == "H" else 0.0)), np.zeros_like(s)
    lo = BASIN + (MESA_RISE if a == "H" else 0.0)
    hi = BASIN + (MESA_RISE if b == "H" else 0.0)
    h = lo + (hi - lo) * smoothstep(MESA_LOW, MESA_HIGH, bend(s, p))
    wash = np.zeros_like(s)
    if "w" in flags:
        wash = 1 - smoothstep(0, ARROYO_HALF_WIDTH / CELL, np.abs(s - p))
        h = h - ARROYO_DEPTH * wash
    return h, wash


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
    crossed = [k for k in range(4) if "w" in seams[k][2]]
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

    h, wash = settle(LAND, rng, h, wash, outer_edges([(0, 0)], edges), x, z)
    if "S" in corners:
        h = coast(h, seams, corners, x, z, nu, nv, rag)
    return h, wash


def mesa_share(corners, k):
    """Corner k's value in the corner mask: 1 for a mesa. A sea corner takes its land neighbours'
    mean, so a mesa runs out to its cliff coast and a basin to its beach."""
    if corners[k] != "S":
        return 1.0 if corners[k] == "H" else 0.0
    land = [corners[j] == "H" for j in ((k - 1) % 4, (k + 1) % 4) if corners[j] != "S"]
    return sum(land) / len(land) if land else 0.0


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
    return settle(LAND, rng, np.full_like(x, BASIN), np.zeros_like(x), outer, x, z, 1 - pad)


def build_upper(seed, cells, lobes, radii, cap):
    """An all-mesa box over `cells` carrying an upper mesa (UPPER): each lobe after the first
    overlaps an earlier one, and a lobe whose apron would reach UPPER_ROOM of an edge is drawn again."""
    rng = np.random.default_rng(seed)
    cols, rows = max(c[0] for c in cells) + 1, max(c[1] for c in cells) + 1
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
    return settle(LAND, rng, BASIN + MESA_RISE + up, np.zeros_like(x), outer, x, z)


def ground(h, wash):
    out = []
    for b in range((h.shape[0] - 1) // 2):
        for a in range((h.shape[1] - 1) // 2):
            q = h[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2]
            slope = (q.max() - q.min()) / (2 * SPACING)
            mean = q.mean()
            w = wash[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2].mean()
            out.append(WATER if q.max() < 0 else ROCK if slope > CLIFF_SLOPE
                       else SCRUB if mean > BASIN + MESA_TOP_RISE or w > WASH_SCRUB else SAND)
    return "".join(out)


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


def plain(edges, kind, seed):
    """A one-cell tile's heights and ground, with the interior feature `kind` names (its variant number dropped)."""
    h, wash = build(edges, seed, kind and kind.rstrip("0123456789"))
    return h, ground(h, wash)


def base(seed):
    h, wash = build_base(seed)
    return h, ground(h, wash)


def airfield(seed):
    """The airfield's heights and ground, its runway, taxiway and apron quads paved."""
    h, wash = build_base(seed, AIRFIELD_CELLS, airfield_pad)
    cols = max(c[0] for c in AIRFIELD_CELLS) + 1
    paved = list(ground(h, wash))
    for a0, b0, a1, b1 in AIRFIELD_PAVED:
        for b in range(b0, b1):
            for a in range(a0, a1):
                assert np.ptp(h[2 * b:2 * b + 3, 2 * a:2 * a + 3]) == 0, (a, b)
                paved[b * cols * QUADS + a] = PAVED
    return h, "".join(paved)


def upper(cells, lobes, radii, cap, seed):
    h, wash = build_upper(seed, cells, lobes, radii, cap)
    return h, ground(h, wash)


def jobs():
    """The desert's tiles in seed order: each kind added went last, so every older tile kept its seed
    and the solver its old worlds."""
    out = []
    one = lambda edges, kind, weight: ("-".join(edges) + (f"-{kind}" if kind else ""), None, edges, weight, partial(plain, edges, kind))
    # The weight of a corner and arroyo pattern is shared among its crossing positions, so adding
    # positions keeps the old balance of basin, mesa and arroyo.
    inland = patterns(LAND, [["H" if bits >> k & 1 else "L" for k in range(4)] for bits in range(16)])
    share = shares(inland)
    for edges in inland:
        mesas = sum(e[0] == "H" for e in edges)
        if mesas == 4:
            out.append(one(edges, None, MESA_PLAIN * WEIGHT_BY_MESA[4]))
            for kind, variants, each in MESA_INTERIOR:
                out += [one(edges, f"{kind}{v + 1}", each * WEIGHT_BY_MESA[4]) for v in range(variants)]
            continue
        washed = any("w" in e for e in edges)
        weight = class_weight([e[0] for e in edges]) * (WASH_WEIGHT if washed else 1.0) / share[coarse(edges)]
        out.append(one(edges, None, weight + (BASIN_OPEN if mesas == 0 and not washed else 0.0)))
        if mesas == 0 and not washed:
            for kind, variants, each in INTERIOR:
                out += [one(edges, f"{kind}{v + 1}", each) for v in range(variants)]
    out.append(("base-flat", BASE_CELLS, [BASE_SEAM] * BASE_EDGES, 0.0, base))
    # The game lays the sea corners, so a weight only sets a coast's land corners: by WEIGHT_BY_MESA,
    # all-mesa land as a plateau, so a lone basin or mesa corner on a coast is as rare as inland.
    coast_set = patterns(LAND, [c for c in itertools.product("LHS", repeat=4) if "S" in c])
    share = shares(coast_set)
    for edges in coast_set:
        weight = class_weight([e[0] for e in edges])
        weight *= WASH_WEIGHT if any("w" in e for e in edges) else 1.0
        out.append(one(edges, None, weight / share[coarse(edges)]))
    out += [one(["LL"] * 4, f"group{v + 1}", GROUP_WEIGHT) for v in range(GROUPS)]
    out.append(("airfield", AIRFIELD_CELLS, [BASE_SEAM] * 10, 0.0, airfield))
    for v, (size, lobes, radii, cap) in enumerate(UPPER):
        cells = [(cx, cz) for cz in range(size[1]) for cx in range(size[0])]
        out.append((f"upper-{size[0]}x{size[1]}-{v + 1}", cells, ["HH"] * (2 * (size[0] + size[1])), UPPER_WEIGHT,
                    partial(upper, cells, lobes, radii, cap)))
    return out


if __name__ == "__main__":
    write(LAND)
