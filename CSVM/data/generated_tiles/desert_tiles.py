"""Builds the generated desert's basic 1 km tiles into desert.json beside this script.

A tile's four corners are each basin (L) or mesa (H), and an edge whose two corners are both
basin may carry an arroyo across its middle. An edge's seam is named by its corners in the order
the tile walks its edges (+x, +z, -x, -z, counter-clockwise seen from +y) plus "w" for an arroyo,
so "LH" climbs onto a mesa and its neighbour reads the same edge as "HL". Every seam name fixes
the height along the edge (seam_profile), and each tile's heights are pinned to those profiles
near its edges, so two tiles with the same seam meet exactly. One tile is made for every corner
and arroyo pattern up to rotation, which means any grid of corners has a tile for each cell.

Heights are sampled every 32 m (33 x 33 per tile, row-major from -z, then -x), and the ground of
each 64 m quad (0 sand, 1 scrub, 2 rock) is read off them by the rules the prototype used.
"""

import json
import os
import sys

import numpy as np

sys.dont_write_bytecode = True

CELL = 1024.0
N = 32
SPACING = CELL / N
QUADS = 16

BASIN = 120.0
MESA_RISE = 150.0
BASIN_RELIEF = 12.0
ARROYO_DEPTH = 25.0
ARROYO_HALF_WIDTH = 60.0

# Within BAND_IN of an edge the height is the seam profile, by BAND_OUT the tile's own. The
# profiles are flat for the first BAND_OUT at either end, so two edges agree near their corner.
BAND_IN = 32.0
BAND_OUT = 160.0

# The mesa's cliff: the corner mask crosses this band (0..1), about 160 m wide along an edge.
MESA_LOW = 0.42
MESA_HIGH = 0.58

CLIFF_SLOPE = 0.7
MESA_TOP_RISE = 60.0
WASH_SCRUB = 0.4

EROSION_PASSES = 6
TALUS_SLOPE = 1.6
EROSION_RATE = 0.25

# Each edge walks from one corner to the next; corners as (u, v) in tile units.
CORNERS = [(1, 0), (1, 1), (0, 1), (0, 0)]

# Weight per mesa corner count, so most of the desert is basin.
WEIGHT_BY_MESA = {0: 5.0, 1: 1.0, 2: 1.0, 3: 1.0, 4: 1.5}
WASH_WEIGHT = 0.5


def smoothstep(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def value_noise(rng, x, wavelength, z=None):
    """Smooth 0..1 noise over metres x (and z), one lattice point per wavelength."""
    fx = np.asarray(x, dtype=float) / wavelength
    size = int(np.ceil(CELL / wavelength)) + 3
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


def fbm(rng, x, z, wavelength, octaves):
    total, weight, out = 0.0, 0.5, 0.0
    for _ in range(octaves):
        out = out + value_noise(rng, x, wavelength, z) * weight
        total += weight
        wavelength /= 2
        weight /= 2
    return out / total


def seam_profile(label, s):
    """Height and wash along an edge named `label`, at s = 0..1 in the edge's own walk. Depends on
    the name alone, and reads the same from the other side: profile("HL", 1 - s) equals
    profile("LH", s)."""
    a, b, arroyo = label[0], label[1], label.endswith("w")
    lo = BASIN + (MESA_RISE if a == "H" else 0.0)
    hi = BASIN + (MESA_RISE if b == "H" else 0.0)
    h = lo + (hi - lo) * smoothstep(MESA_LOW, MESA_HIGH, s)
    if a == b:
        # A gentle swell, the same backwards as forwards, zero over both ends.
        rng = np.random.default_rng(11 if a == "L" else 12)
        f = value_noise(rng, s * CELL, CELL / 4)
        rng = np.random.default_rng(11 if a == "L" else 12)
        g = value_noise(rng, (1 - s) * CELL, CELL / 4)
        ends = smoothstep(0.16, 0.35, s) * smoothstep(0.16, 0.35, 1 - s)
        h = h + BASIN_RELIEF * (f + g - 1) * ends
    wash = np.zeros_like(s)
    if arroyo:
        wash = 1 - smoothstep(0, ARROYO_HALF_WIDTH / CELL, np.abs(s - 0.5))
        h = h - ARROYO_DEPTH * wash
    return h, wash


def edge_frame(k, u, v):
    """Edge k's walk position s and the distance to it in metres, for tile coordinates u, v."""
    return [(v, (1 - u) * CELL), (1 - u, (1 - v) * CELL), (1 - v, u * CELL), (u, v * CELL)][k]


def labels(corners, washes):
    return [corners[k] + corners[(k + 1) % 4] + ("w" if washes[k] else "") for k in range(4)]


def segment_distance(px, pz, ax, az, bx, bz):
    dx, dz = bx - ax, bz - az
    t = np.clip(((px - ax) * dx + (pz - az) * dz) / (dx * dx + dz * dz), 0, 1)
    return np.hypot(px - (ax + t * dx), pz - (az + t * dz)), t


def pin_edges(h, wash, edges, u, v):
    for k, label in enumerate(edges):
        s, d = edge_frame(k, u, v)
        ph, pw = seam_profile(label, s)
        w = 1 - smoothstep(BAND_IN, BAND_OUT, d)
        h = h * (1 - w) + ph * w
        wash = wash * (1 - w) + pw * w
    return h, wash


def erode(h):
    n = h.shape[0]
    max_step = TALUS_SLOPE * SPACING
    for _ in range(EROSION_PASSES):
        delta = np.zeros_like(h)
        for j in range(1, n - 1):
            for i in range(1, n - 1):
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


def build(corners, washes, seed):
    rng = np.random.default_rng(seed)
    idx = np.arange(N + 1) * SPACING
    x, z = np.meshgrid(idx, idx)
    u, v = x / CELL, z / CELL
    edges = labels(corners, washes)
    inner = smoothstep(BAND_IN, 300, np.minimum.reduce([u, 1 - u, v, 1 - v]) * CELL)

    hc = {c: 1.0 if corners[k] == "H" else 0.0 for k, c in enumerate(CORNERS)}
    mask = (hc[(0, 0)] * (1 - u) * (1 - v) + hc[(1, 0)] * u * (1 - v)
            + hc[(1, 1)] * u * v + hc[(0, 1)] * (1 - u) * v)
    mask = mask + 0.7 * (fbm(rng, x, z, 500, 3) - 0.5) * inner
    mesa = smoothstep(MESA_LOW, MESA_HIGH, mask)
    tier = smoothstep(0.85, 0.9, mask) * inner
    basin = BASIN_RELIEF * 2 * (fbm(rng, x, z, 400, 3) - 0.5) * inner
    h = BASIN + basin + mesa * MESA_RISE * (1 + 0.2 * (fbm(rng, x, z, 700, 2) - 0.5) * inner) + tier * 40

    # Arroyos run from each crossed edge's midpoint toward a wandering middle; a lone one dies out.
    mids = [(1, 0.5), (0.5, 1), (0, 0.5), (0.5, 0)]
    cx = 0.5 + 0.1 * (rng.random() - 0.5)
    cz = 0.5 + 0.1 * (rng.random() - 0.5)
    wx = x + 80 * (fbm(rng, x, z, 300, 2) - 0.5) * inner
    wz = z + 80 * (fbm(rng, x, z, 300, 2) - 0.5) * inner
    crossed = [k for k in range(4) if washes[k]]
    channel = np.zeros_like(h)
    for k in crossed:
        mx, mz = mids[k]
        d, t = segment_distance(wx, wz, mx * CELL, mz * CELL, cx * CELL, cz * CELL)
        c = 1 - smoothstep(0, ARROYO_HALF_WIDTH, d)
        if len(crossed) == 1:
            c = c * (1 - smoothstep(0.4, 0.9, t))
        channel = np.maximum(channel, c)
    wash = channel * (1 - mesa)
    h = h - ARROYO_DEPTH * wash

    h, wash = pin_edges(h, wash, edges, u, v)
    h, wash = pin_edges(erode(h), wash, edges, u, v)
    return edges, h, wash


def ground(h, wash):
    out = []
    for b in range(QUADS):
        for a in range(QUADS):
            q = h[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2]
            slope = (q.max() - q.min()) / (2 * SPACING)
            mean = q.mean()
            w = wash[2 * b:2 * b + 3:2, 2 * a:2 * a + 3:2].mean()
            out.append("2" if slope > CLIFF_SLOPE else "1" if mean > BASIN + MESA_TOP_RISE or w > WASH_SCRUB else "0")
    return "".join(out)


def canonical_patterns():
    """Every corner and arroyo pattern, one per rotation class."""
    seen, out = set(), []
    for bits in range(16):
        corners = ["H" if bits >> k & 1 else "L" for k in range(4)]
        open_edges = [k for k in range(4) if corners[k] == "L" and corners[(k + 1) % 4] == "L"]
        for wbits in range(1 << len(open_edges)):
            washes = [False] * 4
            for n, k in enumerate(open_edges):
                washes[k] = bool(wbits >> n & 1)
            key = min(tuple(corners[(k + r) % 4] + str(int(washes[(k + r) % 4])) for k in range(4)) for r in range(4))
            if key not in seen:
                seen.add(key)
                out.append((corners, washes))
    return out


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    tiles = []
    for seed, (corners, washes) in enumerate(canonical_patterns()):
        edges, h, wash = build(corners, washes, 100 + seed)
        weight = WEIGHT_BY_MESA[corners.count("H")] * (WASH_WEIGHT if any(washes) else 1.0)
        tiles.append({
            "name": "".join(corners) + "-" + "".join("w" if w else "." for w in washes),
            "edges": edges,
            "weight": weight,
            "heights": [round(float(y), 1) for y in h.ravel()],
            "ground": ground(h, wash),
        })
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
    print(f"{len(tiles)} tiles")


if __name__ == "__main__":
    main()
