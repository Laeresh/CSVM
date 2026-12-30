"""The ridge-and-valley biome's set pieces, as a kit of pieces the world's placer assembles in code
(SetPieceKit.cs): a stone-arch rail viaduct, a rail tunnel's portals and lining in two bores, and a
concrete gravity dam; and their works and a road trestle, each a destructible with a wreck and a far
stand-in.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species setpieces.
Writes models/<piece>.glb.bin beside the coal-town set, and the baked textures: one shared atlas per
landmark kit (viaduct, tunnel, dam: every piece of a kit wears it, so a 400 m viaduct draws
one texture) and the works' own <model>.jpg.bin, _n and _wreck as coal_town.py writes them. It
never rewrites the coal-town files; --only names the models to write.

The landmark pieces stand and never die: their files hold near0, far and collision* and no wreck.
Their hulls leave every opening a plane flies through free. A tunnel lining's inside is the node
unlit0, which GeneratedModels draws with the sun off, so the bore shows its baked soot, niches and
lamps and not a sunlit tube.

Frames, metres, Y up. A viaduct or tunnel piece runs along X: its y = 0 is the rail formation
(GeneratedRail's span height, the ballast's foot), the track's middle at z = 0. A dam piece runs
along X with its crest road at y = 0 and the lake toward -Z. A pier's, a starling's and a works
model's origin is at its foot. A trestle piece runs along X, its origin on the river's bed. The kit's numbers below are SetPieceKit's; keep them in step.
"""

import argparse
import math
import os
import sys
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "model_kit"))
sys.path.insert(0, HERE)
import coal_town as A  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import (V, Model, Mesh, beam, box, col_box, col_cyl, col_prism, cylinder, door, moved,  # noqa: E402
                       obox, poly, prism, put, railing, rot, scatter, slab, stairs, window)

cb = K.cb
bpy = cb.bpy
vb = cb.vb
UP = np.array((0.0, 1.0, 0.0))

# The bore's daylight steps: the share of the mouth's light left on the lining, mouth to deep in.
LIGHT_LEVELS = (0.22, 0.18, 0.155, 0.14, 0.135, 0.13)

# The coal-town table, then this kit's photos. A tuple asset is lettering: (paint stem, lines, ink).
MATS = A.MATS + [
    ("ashlar", "sandstone_blocks_05", 3.0, (1.05, 1.05, 1.03), None, 0.0),
    ("dressed", "stone_block_wall", 2.1, (1.55, 1.52, 1.45), None, 0.0),
    # Weathered pale grey: the board pattern kept, the wood's brown painted out.
    ("formed", "wood_textured_concrete", 1.8, (1.0, 1.0, 1.0), (0.72, 0.72, 0.69), 1.0),
    ("ballast", "gravel_stones", 2.0, (0.78, 0.75, 0.70), None, 0.0),
    ("cinder", "gravel_stones", 2.0, (0.30, 0.29, 0.28), None, 0.0),
    ("ties", "weathered_planks", 2.0, (0.42, 0.36, 0.31), None, 0.0),
] + [
    # The bore's brick and soot in daylight steps, from the mouth (0) to the dark deep in (LIGHT_STEPS - 1).
    (k + str(i), "red_brick", 1.4, tuple(v * c for c in col), None, 0.0)
    for i, v in enumerate(LIGHT_LEVELS)
    for k, col in (("brick_l", (0.55, 0.45, 0.41)), ("soot_l", (0.16, 0.145, 0.135)),
                   ("smoke_l", (0.45, 0.38, 0.35)), ("crown_l", (0.34, 0.30, 0.28)))
] + [
    ("pool", "GEN:pool", None, (1.0, 1.0, 1.0), None, 0.0),
    ("sheen", None, 1.0, (0.045, 0.05, 0.055), None, 0.0),
    ("tunnel_floor", "gravel_stones", 2.0, (0.20, 0.19, 0.18), None, 0.0),
    ("moss", "gravel_stones", 2.0, (0.30, 0.42, 0.18), None, 0.0),
    ("wet", "dirty_concrete", 3.0, (0.60, 0.60, 0.58), None, 0.0),
    ("lime", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.86, 0.87, 0.86), 1.0),
    ("whitewash", "dirty_concrete", 3.0, (1.25, 1.24, 1.18), None, 0.0),
    ("niche", "dirty_concrete", 3.0, (0.30, 0.29, 0.27), None, 0.0),
    ("lamp", None, 1.0, (1.0, 0.80, 0.46), None, 0.0),
    ("foam", "GEN:foam", 4.0, (0.86, 0.89, 0.90), None, 0.0),
    ("water", None, 1.0, (0.035, 0.05, 0.05), None, 0.0),
    # The tailrace's open water, as light as the creek it stands beside.
    ("race", None, 1.0, (0.075, 0.115, 0.10), None, 0.0),
    ("galvanised", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.52, 0.53, 0.52), 0.8),
    ("tank_green", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.20, 0.25, 0.21), 0.85),
    ("porcelain", None, 1.0, (0.36, 0.20, 0.12), None, 0.0),
    ("yard", "gravel_stones", 2.0, (0.66, 0.64, 0.60), None, 0.0),
    ("letters_portal", ("dressed", ("B.H.& L. R.R.", "BLACK HOLLOW", "1911"), (0.07, 0.065, 0.06)), None, (1.55, 1.52, 1.45), None, 0.0),
    ("letters_box", ("trim_brown", ("BX",), (0.84, 0.83, 0.79)), None, (1, 1, 1), None, 0.0),
    ("letters_dam", ("formed", ("1931",), (0.10, 0.10, 0.09)), None, (1, 1, 1), None, 0.0),
    # Deck planks silvered by the sun.
    ("deck", "weathered_planks", 2.0, (1.0, 1.0, 1.0), (0.56, 0.53, 0.48), 0.65),
]
M = {name: i for i, (name, *_) in enumerate(MATS)}
CH = M["char"]
K.configure([t for _, _, t, *_ in MATS], CH)
AS, DR, FO, BA, CI, TI = M["ashlar"], M["dressed"], M["formed"], M["ballast"], M["cinder"], M["ties"]
ST, GL, TM, BRK, CO, GV = M["steel"], M["glass"], M["timber"], M["brick"], M["concrete"], M["galvanised"]

# The glyphs the coal-town font lacks, 5 by 7, the top row first.
A.GLYPHS.update({
    "A": "01110 10001 10001 11111 10001 10001 10001", "C": "01110 10001 10000 10000 10000 10001 01110",
    "K": "10001 10010 10100 11000 10100 10010 10001", "O": "01110 10001 10001 10001 10001 10001 01110",
    "R": "11110 10001 10001 11110 10100 10010 10001", "W": "10001 10001 10001 10101 10101 10101 01010",
    "X": "10001 10001 01010 00100 01010 10001 10001", "9": "01110 10001 10001 01111 00001 00010 01100",
})

# ---- the kit's numbers (SetPieceKit.cs holds the same)

# Viaduct: clear span and pier width at the springing, so one bay is PITCH from pier to pier; the
# springing SPRING under the formation; the face HW either side of the track's middle.
SPAN, PIER_W, PITCH, SPRING, HW = 40.0, 5.0, 45.0, 23.0, 4.5
R_ARCH = SPAN / 2
PIER_HEIGHTS = (4, 8, 12, 16, 20, 24, 28, 32)
# The abutment reaches this far back from its springing face's pier line, wing walls included.
ABUT_BACK = 26.0
# Tunnel: one lining segment, and the portal's own lining behind its face. Each bore: (half width,
# wall height, crown rise) of the clear opening.
SEG, PORTAL_DEPTH = 24.0, 16.0
# A niche lamp's glass: this far under the lamp's top and out from the wall (SetPieceKit.LampsOf).
LAMP_BELOW, LAMP_OFF = 0.2, 0.75
BORES = {"": (20.0, 8.0, 14.0), "_small": (12.0, 6.0, 9.0)}
# Dam: one block or spillway bay along the crest, block and spillway heights under the crest road.
MOD = 15.0
BLOCK_HEIGHTS = (10, 20, 30, 40, 50)
SPILL_HEIGHTS = (30, 40, 50)
# The dam's downstream face: vertical CREST_Z wide for CREST_DROP, then SLOPE across per metre down.
CREST_Z, CREST_DROP, SLOPE = 7.0, 4.0, 0.75


def seeded(name):
    return np.random.default_rng(zlib.crc32(("setpiece:" + name).encode()))


def toe(h):
    """The dam's downstream toe, metres downstream of the upstream face, h under the crest."""
    return CREST_Z + SLOPE * max(h - CREST_DROP, 0.0)


# ---- shared blocks

def quad(m, a, b, c, d, k, out):
    poly(m, [a, b, c, d], k, out)


def col_plan(plan, y0, y1):
    """A closed hull: the convex plan [(x, z)] from y0 to y1."""
    m = Mesh()
    pts0 = [(x, y0, z) for x, z in plan]
    pts1 = [(x, y1, z) for x, z in plan]
    cx, cz = np.mean([p[0] for p in plan]), np.mean([p[1] for p in plan])
    for i in range(len(plan)):
        j = (i + 1) % len(plan)
        quad(m, pts0[i], pts0[j], pts1[j], pts1[i], 0, ((plan[i][0] + plan[j][0]) / 2 - cx, 0, (plan[i][1] + plan[j][1]) / 2 - cz))
    poly(m, pts1, 0, UP)
    poly(m, pts0, 0, -UP)
    return m


def col_xprism(prof, x0, x1):
    """A hull whose convex cross-section prof [(z, y)] runs along X from x0 to x1."""
    m = Mesh()
    prism(m, [(-z, y) for z, y in prof], x0, x1, 0, 0, bottom=True)
    return moved(m, rot(ry=90))


def col_frustum_rect(hx0, hz0, hx1, hz1, y0, y1, cx=0.0, cz=0.0):
    m = Mesh()
    lo = [(-hx0, -hz0), (hx0, -hz0), (hx0, hz0), (-hx0, hz0)]
    hi = [(-hx1, -hz1), (hx1, -hz1), (hx1, hz1), (-hx1, hz1)]
    for i in range(4):
        j = (i + 1) % 4
        quad(m, (cx + lo[i][0], y0, cz + lo[i][1]), (cx + lo[j][0], y0, cz + lo[j][1]),
             (cx + hi[j][0], y1, cz + hi[j][1]), (cx + hi[i][0], y1, cz + hi[i][1]), 0,
             ((lo[i][0] + lo[j][0]) / 2, 0, (lo[i][1] + lo[j][1]) / 2))
    poly(m, [(cx + x, y1, cz + z) for x, z in hi], 0, UP)
    poly(m, [(cx + x, y0, cz + z) for x, z in lo], 0, -UP)
    return m


def xprism(m, prof, x0, x1, side, end=None, ends=(False, False)):
    """A cross-section prof [(z, y)] run along X from x0 to x1. Each side faces out by the section's
    winding: prism's centroid test turns the short plumb faces of a long gravity section inward."""
    area = sum(az * by - bz * ay for (az, ay), (bz, by) in zip(prof, prof[1:] + prof[:1]))
    s = 1.0 if area > 0 else -1.0
    for (az, ay), (bz, by) in zip(prof, prof[1:] + prof[:1]):
        poly(m, [(x0, ay, az), (x1, ay, az), (x1, by, bz), (x0, by, bz)], side, (0.0, -s * (bz - az), s * (by - ay)))
    for x, on, o in ((x0, ends[0], -1.0), (x1, ends[1], 1.0)):
        if on:
            poly(m, [(x, y, z) for z, y in prof], side if end is None else end, (o, 0.0, 0.0))
    return m


def frustum_rect(m, hx0, hz0, hx1, hz1, y0, y1, k, cx=0.0, cz=0.0, top=None):
    """A battered rectangular shaft: half sizes (hx0, hz0) at y0 to (hx1, hz1) at y1."""
    lo = [(-hx0, -hz0), (hx0, -hz0), (hx0, hz0), (-hx0, hz0)]
    hi = [(-hx1, -hz1), (hx1, -hz1), (hx1, hz1), (-hx1, hz1)]
    for i in range(4):
        j = (i + 1) % 4
        quad(m, (cx + lo[i][0], y0, cz + lo[i][1]), (cx + lo[j][0], y0, cz + lo[j][1]),
             (cx + hi[j][0], y1, cz + hi[j][1]), (cx + hi[i][0], y1, cz + hi[i][1]), k,
             ((lo[i][0] + lo[j][0]) / 2, 0, (lo[i][1] + lo[j][1]) / 2))
    if top is not None:
        poly(m, [(cx + x, y1, cz + z) for x, z in hi], top, UP)


def track(m, x0, x1, y=0.0, ties=True, spacing=0.55, ballast=None):
    """The single track from x0 to x1 on a deck at y: the ballast to GeneratedTrack's ribbon (crest
    1.9 m either side 0.35 m up, toe 2.9 m), creosoted ties and two rails at 1.435 m gauge."""
    xprism(m, [(-2.9, y), (2.9, y), (1.9, y + 0.35), (-1.9, y + 0.35)], x0, x1, BA if ballast is None else ballast)
    if ties:
        n = int((x1 - x0) / spacing)
        for i in range(n):
            x = x0 + (i + 0.5) * (x1 - x0) / n
            for zs in (-1, 1):
                poly(m, [(x - 0.11, y + 0.30, zs * 1.3), (x + 0.11, y + 0.30, zs * 1.3), (x + 0.11, y + 0.46, zs * 1.3), (x - 0.11, y + 0.46, zs * 1.3)], TI, (0, 0, zs))
            poly(m, [(x - 0.11, y + 0.46, -1.3), (x + 0.11, y + 0.46, -1.3), (x + 0.11, y + 0.46, 1.3), (x - 0.11, y + 0.46, 1.3)], TI, UP)
            for xs in (-1, 1):
                poly(m, [(x + xs * 0.11, y + 0.30, -1.3), (x + xs * 0.11, y + 0.30, 1.3), (x + xs * 0.11, y + 0.46, 1.3), (x + xs * 0.11, y + 0.46, -1.3)], TI, (xs, 0, 0))
    for zc in (-0.7525, 0.7525):
        prof = [(zc - 0.07, y + 0.46), (zc + 0.07, y + 0.46), (zc + 0.02, y + 0.49), (zc + 0.02, y + 0.57),
                (zc + 0.036, y + 0.58), (zc + 0.036, y + 0.62), (zc - 0.036, y + 0.62), (zc - 0.036, y + 0.58),
                (zc - 0.02, y + 0.57), (zc - 0.02, y + 0.49)]
        xprism(m, prof, x0, x1, ST)


def ellipse_arch(cx, cy, a, b, n, t0=0.0, t1=math.pi):
    """Points (x, y) round an elliptical arch about (cx, cy), half span a and rise b, from t0 to t1."""
    return [(cx + a * math.cos(t), cy + b * math.sin(t)) for t in np.linspace(t0, t1, n + 1)]


def voussoirs(m, pts, centre, out_z, depth, proud, k, key=None, gap=0.025, seam=0.0):
    """A ring of voussoirs proud of a wall face in the plane z = out_z (facing sign(out_z) or +Z when
    out_z is 0 and seam set): each block between consecutive arch points, depth long radially
    (alternating), proud of the face; key (depth, proud) for the middle block."""
    s = 1.0 if out_z >= 0 else -1.0
    cx, cy = centre
    n = len(pts) - 1
    for i in range(n):
        (ax, ay), (bx, by) = pts[i], pts[i + 1]
        # Each joint shrunk by gap along the chord, so the joints read.
        d = V((bx - ax, by - ay, 0.0))
        L = np.linalg.norm(d)
        u = d / L
        a = V((ax, ay, 0)) + u * gap
        b = V((bx, by, 0)) - u * gap
        da, db = depth[i % len(depth)], depth[i % len(depth)]
        pr = proud[i % len(proud)]
        if key is not None and i == n // 2:
            da, pr = key
            db = da
        ra = V((a[0] - cx, a[1] - cy, 0))
        rb = V((b[0] - cx, b[1] - cy, 0))
        ra, rb = ra / np.linalg.norm(ra), rb / np.linalg.norm(rb)
        ao, bo = a + ra * da, b + rb * db
        z0, z1 = out_z + seam * s, out_z + s * pr
        f = [(a[0], a[1], z1), (b[0], b[1], z1), (bo[0], bo[1], z1), (ao[0], ao[1], z1)]
        poly(m, f, k, (0, 0, s))
        for p, q, o in ((a, ao, -u), (b, bo, u)):
            poly(m, [(p[0], p[1], z0), (q[0], q[1], z0), (q[0], q[1], z1), (p[0], p[1], z1)], k, o)
        poly(m, [(ao[0], ao[1], z0), (bo[0], bo[1], z0), (bo[0], bo[1], z1), (ao[0], ao[1], z1)], k, (ra + rb) / 2)


def spandrel(m, pts, top, z, k, out):
    """The wall face over an arch: from each chord of pts (x, y) up to the level top, in the plane z."""
    for (ax, ay), (bx, by) in zip(pts, pts[1:]):
        if abs(ax - bx) < 1e-6:
            continue
        poly(m, [(ax, ay, z), (bx, by, z), (bx, top, z), (ax, top, z)], k, out)


def barrel(m, pts, z0, z1, k, centre):
    """The soffit under an arch: each chord of pts carried from z0 to z1, facing the arch's centre."""
    cx, cy = centre
    for (ax, ay), (bx, by) in zip(pts, pts[1:]):
        mid = ((ax + bx) / 2, (ay + by) / 2)
        poly(m, [(ax, ay, z0), (bx, by, z0), (bx, by, z1), (ax, ay, z1)], k, (cx - mid[0], cy - mid[1], 0))


def coping(m, x0, x1, y, z0, z1, k, stone=3.0, t=0.2, rng=None):
    """Coping stones from x0 to x1, t thick on a wall top at y, z0 to z1 across, stone long each."""
    n = max(1, int(round((x1 - x0) / stone)))
    for i in range(n):
        a, b = x0 + (x1 - x0) * i / n + 0.015, x0 + (x1 - x0) * (i + 1) / n - 0.015
        lift = 0.0 if rng is None else rng.uniform(-0.02, 0.02)
        box(m, a, b, y, y + t + lift, z0, z1, k, bottom=True)


def raked_wall(m, p, d, out, L, h0, h1, thick, foot, k, cap, inner=True, stone=1.6):
    """A wing wall from p along d for L, its outer face toward out and thick behind it, its top raked
    from h0 down to h1 under capping stones that overhang 0.15 and a kneeler at the low end."""
    p, d, out = V(p), V(d), V(out)
    b = p + d * L
    q, qb = p - out * thick, b - out * thick

    def at(v, y):
        return (v[0], y, v[2])
    poly(m, [at(p, foot), at(b, foot), at(b, h1), at(p, h0)], k, out)
    if inner:
        poly(m, [at(qb, foot), at(q, foot), at(q, h0), at(qb, h1)], k, -out)
    poly(m, [at(b, foot), at(qb, foot), at(qb, h1), at(b, h1)], k, d)
    # Capping stones down the rake, each its own slab with a joint between.
    n = max(1, int(round(L / stone)))
    o, i = out * 0.15, -out * (thick + 0.15)
    for j in range(n):
        ta, tb = (j + 0.012) / n, (j + 0.988) / n
        pa, pb = p + d * L * ta, p + d * L * tb
        ya, yb = h0 + (h1 - h0) * ta, h0 + (h1 - h0) * tb
        rise = V((0.0, 1.0, 0.0))
        top = [at(pa + o, ya + 0.32), at(pb + o, yb + 0.32), at(pb + i, yb + 0.32), at(pa + i, ya + 0.32)]
        nrm = np.cross(V(top[1]) - V(top[0]), V(top[3]) - V(top[0]))
        poly(m, top, cap, nrm if nrm[1] > 0 else -nrm)
        for e, sgn in ((o, 1), (i, -1)):
            poly(m, [at(pa + e, ya - 0.08), at(pb + e, yb - 0.08), at(pb + e, yb + 0.32), at(pa + e, ya + 0.32)], cap, out * sgn)
        poly(m, [at(pa + o, ya - 0.08), at(pa + i, ya - 0.08), at(pa + i, ya + 0.32), at(pa + o, ya + 0.32)], cap, -d)
        poly(m, [at(pb + o, yb - 0.08), at(pb + i, yb - 0.08), at(pb + i, yb + 0.32), at(pb + o, yb + 0.32)], cap, d)
        poly(m, [at(pa + o, ya - 0.08), at(pb + o, yb - 0.08), at(pb + i, yb - 0.08), at(pa + i, ya - 0.08)], cap, -rise)
    # The kneeler: a square-topped block stopping the rake at the low end.
    c0, c1 = b - d * 1.2 + out * 0.2, b - out * (thick + 0.2)
    lo, hi = h1 - 0.5, h1 + 0.75
    for (u0, u1), nn in (((c0, c0 + d * 1.2), out), ((c1 + d * 0.0 - d * 1.2, c1), -out)):
        poly(m, [at(u0, lo), at(u1, lo), at(u1, hi), at(u0, hi)], cap, nn)
    poly(m, [at(c0, lo), at(c1 - d * 1.2, lo), at(c1 - d * 1.2, hi), at(c0, hi)], cap, -d)
    poly(m, [at(c0 + d * 1.2, lo), at(c1, lo), at(c1, hi), at(c0 + d * 1.2, hi)], cap, d)
    poly(m, [at(c0, hi), at(c0 + d * 1.2, hi), at(c1, hi), at(c1 - d * 1.2, hi)], cap, UP)


def lamp_post(m, at, h, k, lantern):
    """A cast-iron lamp post at the foot at: a fluted post, an arm and a lantern."""
    x, y, z = at
    cylinder(m, x, z, 0.22, y, y + 0.8, 8, k, top=k)
    cylinder(m, x, z, 0.09, y + 0.8, y + h, 6, k)
    cylinder(m, x, z, 0.28, y + h - 0.6, y + h - 0.15, 6, lantern, top=k, cone=0.25)


# ---- the viaduct

def arch_points(n=40):
    return [(R_ARCH * math.cos(t), -SPRING + R_ARCH * math.sin(t)) for t in np.linspace(0, math.pi, n + 1)]


def viaduct_bay():
    """One bay of the stone-arch viaduct, pier line to pier line (x -22.5 to 22.5): a semicircular
    arch of 40 m clear span springing 23 m under the formation, its ring of dressed voussoirs and
    keystone proud of coursed rock-faced spandrels, pilasters over the piers, a string course and the
    parapets with their coping. The deck between the parapets is left open for GeneratedTrack's ribbon,
    which runs across it as it runs along the rest of the line."""
    rng = seeded("viaduct_bay")
    md = Model()
    n = md.near
    half = PITCH / 2
    pts = arch_points(40)
    top = -1.05
    centre = (0.0, -SPRING)
    for s in (-1, 1):
        z = s * HW
        spandrel(n, pts, top, z, AS, (0, 0, s))
        for x0, x1 in ((-half, -R_ARCH), (R_ARCH, half)):
            quad(n, (x0, -SPRING, z), (x1, -SPRING, z), (x1, top, z), (x0, top, z), AS, (0, 0, s))
        ring = arch_points(41)
        depth = [1.45, 1.85]
        proud = [0.10, 0.14, 0.12]
        voussoirs(n, ring, centre, z, depth, proud, DR, key=(2.1, 0.26))
        # Pilasters over each pier, breaking forward of the spandrel from the springing to the string course.
        for x0, x1 in ((-half, -half + 1.1), (half - 1.1, half)):
            box(n, x0, x1, -SPRING, top, *sorted((z, z + s * 0.25)), AS, top=False)
        # The springing course: a dressed band at the impost either side.
        for x0, x1 in ((-half, -R_ARCH), (R_ARCH, half)):
            box(n, x0, x1, -SPRING - 0.45, -SPRING, *sorted((z, z + s * 0.32)), DR, top=True, bottom=True)
        # String course under the parapet, proud of the pilasters.
        box(n, -half, half, top, top + 0.35, *sorted((z, z + s * 0.38)), DR, top=False, bottom=True)
        # The parapet, its inner face toward the track, and its coping.
        quad(n, (-half, top + 0.35, z), (half, top + 0.35, z), (half, 1.05, z), (-half, 1.05, z), AS, (0, 0, s))
        quad(n, (-half, 0.0, s * 4.0), (half, 0.0, s * 4.0), (half, 1.05, s * 4.0), (-half, 1.05, s * 4.0), AS, (0, 0, -s))
        coping(n, -half, half, 1.05, *sorted((s * 3.9, s * 4.62)), DR, rng=rng)
        # A drain spout under the string course over each pier, and the stain it leaves.
        for x in (-half + 0.55, half - 0.55):
            box(n, x - 0.12, x + 0.12, top - 0.25, top - 0.05, *sorted((z, z + s * 0.6)), ST, bottom=True)
    barrel(n, pts, -HW, HW, AS, centre)
    # Hulls: the masonry over the arch in 16 chords from the soffit to the formation, the pier heads,
    # the parapets. The arch's opening is free.
    cp = arch_points(16)
    for (ax, ay), (bx, by) in zip(cp, cp[1:]):
        lo, hi = sorted((ax, bx))
        prof = [(ax, ay), (bx, by), (bx, 0.0), (ax, 0.0)] if ax < bx else [(bx, by), (ax, ay), (ax, 0.0), (bx, 0.0)]
        md.cols.append(col_prism(prof, -HW - 0.4, HW + 0.4))
    for x0, x1 in ((-half, -R_ARCH), (R_ARCH, half)):
        md.cols.append(col_box(x0, x1, -SPRING - 0.45, 0.0, -HW - 0.4, HW + 0.4))
    for s in (-1, 1):
        md.cols.append(col_box(-half, half, 0.0, 1.25, *sorted((s * 3.9, s * 4.62))))
    return md


def viaduct_pier(h):
    """A pier h tall from its foot to the springing: battered 1 in 24 on every face from 5 m by
    9.5 m under its impost course, dressed quoins up its corners and a dressed band every 8 m."""
    def pier():
        rng = seeded("viaduct_pier_%d" % h)
        md = Model()
        n = md.near
        hx1, hz1 = PIER_W / 2, HW + 0.25
        b = 1.0 / 24.0

        def half_at(y):
            return hx1 + b * (h - y), hz1 + b * (h - y)
        hx0, hz0 = half_at(0.0)
        frustum_rect(n, hx0, hz0, hx1, hz1, 0.0, h - 0.45, AS)
        hxi, hzi = half_at(h - 0.45)
        box(n, -hxi - 0.2, hxi + 0.2, h - 0.45, h, -hzi - 0.2, hzi + 0.2, DR, top=True, bottom=True)
        # Quoins: alternate long and short dressed blocks on each corner, a course every 0.75 m.
        y = 0.0
        i = 0
        while y + 0.75 < h - 0.5:
            ax, az = half_at(y + 0.375)
            lx, lz = (1.1, 0.6) if i % 2 == 0 else (0.6, 1.1)
            for sx in (-1, 1):
                for sz in (-1, 1):
                    x0, x1 = sorted((sx * (ax + 0.05), sx * (ax - lx)))
                    z0, z1 = sorted((sz * (az + 0.05), sz * (az - lz)))
                    box(n, x0, x1, y + 0.02, y + 0.73, z0, z1, DR, top=False)
            y += 0.75
            i += 1
        for yb in np.arange(8.0, h - 1.0, 8.0):
            ax, az = half_at(yb)
            box(n, -ax - 0.12, ax + 0.12, yb - 0.3, yb, -az - 0.12, az + 0.12, DR, top=True, bottom=True)
        _ = rng
        md.cols.append(col_frustum_rect(hx0, hz0, hx1 + 0.2, hz1 + 0.2, 0.0, h))
        return md
    return pier


def viaduct_starling():
    """A pointed cutwater round a pier's foot in the river: 6 m below the water to 2.4 m over it,
    pointed up- and downstream (along Z), capped with dressed stone sloping to the pier."""
    md = Model()
    n = md.near
    plan = [(-4.3, -7.6), (0.0, -11.6), (4.3, -7.6), (4.3, 7.6), (0.0, 11.6), (-4.3, 7.6)]
    cap = [(x * 0.9, z * 0.9) for x, z in plan]
    y0, y1, y2 = 0.0, 8.4, 9.4
    c = np.mean(plan, axis=0)
    for pl, ya, yb, k in ((plan, y0, y1, AS),):
        for i in range(len(pl)):
            j = (i + 1) % len(pl)
            quad(n, (pl[i][0], ya, pl[i][1]), (pl[j][0], ya, pl[j][1]), (pl[j][0], yb, pl[j][1]), (pl[i][0], yb, pl[i][1]), k,
                 ((pl[i][0] + pl[j][0]) / 2 - c[0], 0, (pl[i][1] + pl[j][1]) / 2 - c[1]))
    for i in range(len(plan)):
        j = (i + 1) % len(plan)
        quad(n, (plan[i][0], y1, plan[i][1]), (plan[j][0], y1, plan[j][1]), (cap[j][0], y2, cap[j][1]), (cap[i][0], y2, cap[i][1]), DR,
             ((plan[i][0] + plan[j][0]) / 2, 2.0, (plan[i][1] + plan[j][1]) / 2))
    poly(n, [(x, y2, z) for x, z in cap], DR, UP)
    md.cols.append(col_plan(plan, y0, y2))
    return md


def viaduct_abutment():
    """The viaduct's end: its face at x = 2.5 (the pier line at 0) springing the first arch, the
    body back to x = -10 and 40 m down to its foot, and U wing walls back to x = -26 to
    retain the approach bank, raked under capping stones. The parapets run on to the wing walls' end; the bay at
    +X carries them on. Between them lie GeneratedTrack's end fill and ribbon."""
    rng = seeded("viaduct_abutment")
    md = Model()
    n = md.near
    W = HW + 0.5
    front, back, end, foot = PIER_W / 2, -10.0, -ABUT_BACK, -40.0
    top = -1.05
    for s in (-1, 1):
        z = s * W
        quad(n, (back, foot, z), (front, foot, z), (front, top, z), (back, top, z), AS, (0, 0, s))
        box(n, back, front, top, top + 0.35, *sorted((z, z + s * 0.38)), DR, top=False, bottom=True)
        quad(n, (back, top + 0.35, z), (front, top + 0.35, z), (front, 1.05, z), (back, 1.05, z), AS, (0, 0, s))
        quad(n, (back, 0.0, s * 4.0), (front, 0.0, s * 4.0), (front, 1.05, s * 4.0), (back, 1.05, s * 4.0), AS, (0, 0, -s))
        quad(n, (back, top, z), (back, top, s * 4.0), (back, 1.05, s * 4.0), (back, 1.05, z), AS, (-1, 0, 0))
        coping(n, back, front, 1.05, *sorted((s * 3.9, s * 4.62)), DR, rng=rng)
        # The wing wall: raked down to 14 m under the formation under its capping stones.
        raked_wall(n, (back, 0.0, z), (-1.0, 0.0, 0.0), (0.0, 0.0, s), back - end, top, -14.0, 1.0, foot * 0.5, AS, DR)
        # A pilaster at the face's corner.
        box(n, front - 1.4, front, foot, top, *sorted((z, z + s * 0.3)), AS, top=False)
    # The face under the springing, its springing course, and a plinth of dressed stone.
    quad(n, (front, foot, -W), (front, foot, W), (front, -SPRING, W), (front, -SPRING, -W), AS, (1, 0, 0))
    box(n, front - 0.2, front + 0.32, -SPRING - 0.45, -SPRING, -W - 0.3, W + 0.3, DR, bottom=True)
    md.cols += [col_box(back, front, foot, 0.0, -W, W), col_box(end, back, -14.0, 0.0, -W, W)]
    for s in (-1, 1):
        md.cols.append(col_box(back, front, 0.0, 1.25, *sorted((s * 3.9, s * 4.62))))
    return md


# ---- the tunnel

def bore_profile(a, wall, rise, n=16):
    """The clear opening's outline (z, y) from the floor at -a up the wall, over the crown and down to
    the floor at +a."""
    crown = [(z, y) for z, y in ellipse_arch(0.0, wall, a, rise, n, math.pi, 0.0)]
    return [(-a, 0.0)] + crown + [(a, 0.0)]


LIGHT_STEPS = len(LIGHT_LEVELS)
LIGHT_FALL = 22.0


def light_step(d):
    """The daylight step at d metres in from a mouth: it falls off over the first 60 to 80 m."""
    v = LIGHT_LEVELS[-1] + (LIGHT_LEVELS[0] - LIGHT_LEVELS[-1]) * math.exp(-max(d, 0.0) / LIGHT_FALL)
    return min(range(LIGHT_STEPS), key=lambda i: abs(LIGHT_LEVELS[i] - v))


def tunnel_inside(m, a, wall, rise, x0, x1, inset=None, niches=True, slice_=4.0):
    """The lining's inside from x0 to x1: brick walls, a smoke-darkened crown, construction rings every
    12 m, whitewashed refuge niches with a lamp and its warm pool, alternating sides every 12 m, the
    dark cinder floor, its drains with a wet sheen line, and the track. inset is how far x0 lies in
    from the nearer mouth, x running inward; None is deep in, where no daylight reaches. Returns the
    lamps' glass points."""
    prof = bore_profile(a, wall, rise)
    rings = [x for x in np.arange(x0, x1 + 0.01, 12.0)]

    def step(x):
        return LIGHT_STEPS - 1 if inset is None else light_step(inset + x - x0)

    def mat(mid, x):
        # The smoke darkens the crown in two steps toward its middle and leaves it brick, so the crown keeps the
        # photo's relief and meets the walls without an edge.
        across = abs(mid[0]) / a if mid[1] > wall else 1.0
        return M[("crown_l" if across < 0.4 else "smoke_l" if across < 0.7 else "brick_l") + str(step(x))]
    spots = []
    if niches:
        for j, x in enumerate(np.arange(x0 + 6.0, x1, 12.0)):
            spots.append((x, 1 if j % 2 == 0 else -1))
    # Slices along the bore, each in its daylight step; the walls split round each niche, 2.4 m wide,
    # 2.6 m high and 1 m into the lining.
    cuts_all = sorted({x0, x1} | {c for x, _ in spots for c in (x - 1.2, x + 1.2)}
                      | set(np.arange(x0, x1, slice_).tolist()))
    for (za, ya), (zb, yb) in zip(prof, prof[1:]):
        mid = ((za + zb) / 2, (ya + yb) / 2)
        inner = (0.0, wall * 0.6 - mid[1], -mid[0])
        is_wall = abs(za - zb) < 1e-6
        s = (1 if za > 0 else -1) if is_wall else 0
        holes = [(x - 1.2, x + 1.2) for x, side in spots if side == s] if is_wall else []
        for xa, xb in zip(cuts_all, cuts_all[1:]):
            xm = (xa + xb) / 2
            k = mat(mid, xm)
            if any(h0 - 1e-6 <= xa and xb <= h1 + 1e-6 for h0, h1 in holes):
                # Over the niche only.
                lo, hi = min(ya, yb), max(ya, yb)
                if hi > 2.6:
                    poly(m, [(xa, max(lo, 2.6), za), (xb, max(lo, 2.6), za), (xb, hi, za), (xa, hi, za)], k, inner)
                continue
            poly(m, [(xa, ya, za), (xb, ya, za), (xb, yb, zb), (xa, yb, zb)], k, inner)
    ww = M["niche"]
    lamps = []
    for x, s in spots:
        za = s * a
        zb_ = za + s * 1.0
        lo = 0.0
        poly(m, [(x - 1.2, lo, zb_), (x + 1.2, lo, zb_), (x + 1.2, 2.6, zb_), (x - 1.2, 2.6, zb_)], ww, (0, 0, -s))
        for xe, o in ((x - 1.2, 1), (x + 1.2, -1)):
            poly(m, [(xe, lo, za), (xe, lo, zb_), (xe, 2.6, zb_), (xe, 2.6, za)], ww, (o, 0, 0))
        poly(m, [(x - 1.2, 2.6, za), (x + 1.2, 2.6, za), (x + 1.2, 2.6, zb_), (x - 1.2, 2.6, zb_)], ww, -UP)
        poly(m, [(x - 1.2, lo + 0.02, za), (x + 1.2, lo + 0.02, za), (x + 1.2, lo + 0.02, zb_), (x - 1.2, lo + 0.02, zb_)], CI, UP)
        # The lamp over the niche, and its warm pool on the wall round it and on the floor below.
        ly = min(4.2, wall - 0.6)
        obox(m, (x, ly, za), (0, 0, -s), -0.08, 0.08, -0.5, 0.0, 0.0, 0.45, ST)
        obox(m, (x, ly, za), (0, 0, -s), -0.32, 0.32, 0.0, 0.18, 0.15, 0.75, ST)
        obox(m, (x, ly, za), (0, 0, -s), -0.24, 0.24, -0.42, 0.0, 0.25, 0.65, M["lamp"])
        # The pools are ellipses inscribed in their texture, so no square edge shows on the dark brick.
        zp = za - s * 0.03
        yc, ry = (2.65 + ly + 1.4) / 2, (ly + 1.4 - 2.65) / 2
        ring = [(math.cos(k * math.pi / 8), math.sin(k * math.pi / 8)) for k in range(16)]
        poly(m, [(x + 3.0 * c, yc + ry * sn, zp) for c, sn in ring], M["pool"], (0, 0, -s))
        zc = za - s * 2.4
        poly(m, [(x + 2.6 * c, 0.04, zc + 1.6 * sn) for c, sn in ring], M["pool"], UP)
        lamps.append((x, ly - LAMP_BELOW, s * (a - LAMP_OFF)))
    # Construction rings: a brick band 0.6 m wide, 0.12 proud, round the walls and crown.
    for x in rings:
        for (za, ya), (zb, yb) in zip(prof, prof[1:]):
            mid = ((za + zb) / 2, (ya + yb) / 2)
            c = V((0.0, wall * 0.6, 0.0))
            pa, pb = V((0.0, ya, za)), V((0.0, yb, zb))
            ia = pa + (c - pa) / np.linalg.norm(c - pa) * 0.12
            ib = pb + (c - pb) / np.linalg.norm(c - pb) * 0.12
            xa, xb = max(x - 0.3, x0), min(x + 0.3, x1)
            inner = (0.0, wall * 0.6 - mid[1], -mid[0])
            k = mat(mid, x)
            poly(m, [(xa, ia[1], ia[2]), (xb, ia[1], ia[2]), (xb, ib[1], ib[2]), (xa, ib[1], ib[2])], k, inner)
            for xe, o in ((xa, -1), (xb, 1)):
                if x0 < xe < x1:
                    poly(m, [(xe, ya, za), (xe, yb, zb), (xe, ib[1], ib[2]), (xe, ia[1], ia[2])], k, (o, 0, 0))
    # The floor: dark cinder, the drains' standing water with a wet sheen at their edge, the track. The cinder runs whole
    # under the ballast, so no seam at the ballast's toe opens onto the sky below.
    TF = M["tunnel_floor"]
    for z0, z1, k in ((-a, -a + 0.8, M["water"]), (-a + 0.8, -a + 0.9, M["sheen"]), (-a + 0.9, a - 0.9, TF),
                      (a - 0.9, a - 0.8, M["sheen"]), (a - 0.8, a, M["water"])):
        poly(m, [(x0, 0.02, z0), (x1, 0.02, z0), (x1, 0.02, z1), (x0, 0.02, z1)], k, UP)
    track(m, x0, x1, ties=True, ballast=TF)
    return lamps

def tunnel_cols(md, a, wall, rise, x0, x1, t=1.2):
    """Hulls: the floor slab, each wall and the crown in chords, the bore free."""
    md.cols.append(col_box(x0, x1, -2.0, 0.0, -a - t, a + t))
    prof = bore_profile(a, wall, rise, 8)
    for (za, ya), (zb, yb) in zip(prof, prof[1:]):
        pa, pb = V((za, ya)), V((zb, yb))
        oa = pa + (pa - V((0.0, wall))) / max(np.linalg.norm(pa - V((0.0, wall))), 1e-6) * t
        ob = pb + (pb - V((0.0, wall))) / max(np.linalg.norm(pb - V((0.0, wall))), 1e-6) * t
        if abs(za - zb) < 1e-6:
            s = 1 if za > 0 else -1
            oa, ob = V((za + s * t, ya)), V((zb + s * t, yb))
        quad_ = [tuple(pa), tuple(pb), tuple(ob), tuple(oa)]
        # Order the section anticlockwise for the prism.
        cz, cy = np.mean([q[0] for q in quad_]), np.mean([q[1] for q in quad_])
        quad_.sort(key=lambda q: math.atan2(q[1] - cy, q[0] - cz))
        md.cols.append(col_xprism(quad_, x0, x1))


def tunnel_outside(m, a, wall, rise, x0, x1, k, t=1.2, n=8):
    """The lining's back, for a lining standing clear of its hill (a test row, a thin cover)."""
    prof = bore_profile(a, wall, rise, n)
    out = []
    for z, y in prof:
        if y <= 1e-6:
            out.append((z + (t if z > 0 else -t), y))
        else:
            d = V((z, y - wall))
            L = np.linalg.norm(d)
            out.append(tuple(V((z, y)) + d / L * t) if L > 1e-6 else (z, y + t))
    for (za, ya), (zb, yb) in zip(out, out[1:]):
        mid = ((za + zb) / 2, (ya + yb) / 2)
        poly(m, [(x0, ya, za), (x1, ya, za), (x1, yb, zb), (x0, yb, zb)], k, (0, mid[1] - wall * 0.5, mid[0]))
    for x, s in ((x0, -1), (x1, 1)):
        for (za, ya), (zb, yb), (zc, yc), (zd, yd) in zip(prof, prof[1:], out[1:], out):
            poly(m, [(x, ya, za), (x, yb, zb), (x, yc, zc), (x, yd, zd)], k, (s, 0, 0))


def tunnel_lining(suffix, mouth=False):
    """A lining piece: deep in, one SEG segment in the dark; or the mouth piece, two segments long
    behind a portal, carrying the daylight's fall from PORTAL_DEPTH in to where the dark begins."""
    a, wall, rise = BORES[suffix]
    length = 2 * SEG if mouth else SEG

    def build():
        md = Model()
        md.unlit = Mesh()
        md.lamps = tunnel_inside(md.unlit, a, wall, rise, 0.0, length, inset=PORTAL_DEPTH if mouth else None)
        tunnel_outside(md.near, a, wall, rise, 0.0, length, M["coal"])
        tunnel_outside(md.far, a, wall, rise, 0.0, length, M["coal"], n=4)
        tunnel_cols(md, a, wall, rise, 0.0, length)
        return md
    return build

def tunnel_portal(suffix):
    """A portal: its face at x = 0 facing -X, the opening's ring of dressed voussoirs with a keystone,
    quoined jambs, buttresses either side, a string course and a coped parapet, the date stone, wing
    walls splayed back along the cutting and stepping down, and the mouth's first 16 m of lining,
    paler where daylight reaches it."""
    a, wall, rise = BORES[suffix]

    def build():
        rng = seeded("tunnel_portal" + suffix)
        md = Model()
        md.unlit = Mesh()
        n = md.near
        crown = wall + rise
        big = a > 15
        rd = 1.45 if big else 0.75
        key = 3.2 * rd
        # The parapet over the string course: a tall blocking course on the big bore.
        P = 4.0 if big else 0.9
        dw, dh = (8.4, 3.6) if big else (6.0, 2.6)
        sc = crown + key + 0.4
        H = sc + 0.6 + dh + 1.2
        W = a + 0.4 * a + 4.0
        foot = -1.0
        face = 0.0
        # The face round the opening: a skin from each chord of the opening up to the parapet, and
        # the jamb panels either side down to the floor.
        prof = bore_profile(a, wall, rise, 24)
        arch = [(z, y) for z, y in prof if y >= wall - 1e-6]
        for (za, ya), (zb, yb) in zip(arch, arch[1:]):
            poly(n, [(face, ya, za), (face, yb, zb), (face, H, zb), (face, H, za)], AS, (-1, 0, 0))
        for s in (-1, 1):
            poly(n, [(face, foot, s * a), (face, foot, s * W), (face, H, s * W), (face, H, s * a)], AS, (-1, 0, 0))
        # Voussoirs round the crown, proud of the face toward -X, built in the XY plane and turned.
        ring = Mesh()
        vpts = [(z, y) for z, y in ellipse_arch(0.0, wall, a, rise, 31)]
        voussoirs(ring, vpts, (0.0, wall - rise * 0.3), 0.0, [1.6 * rd, 2.1 * rd], [0.22, 0.3, 0.26], DR, key=(key, 0.6), seam=0.0)
        put(n, ring, rot(ry=-90), (face, 0, 0))
        # Quoins up the jambs, alternately long and short.
        y, i = 0.0, 0
        while y + 0.9 <= wall + 0.01:
            L = 1.3 if i % 2 == 0 else 0.8
            for s in (-1, 1):
                z0, z1 = sorted((s * a, s * (a + L)))
                box(n, face - 0.22, face, y + 0.03, y + 0.87, z0, z1, DR, top=False)
            y += 0.9
            i += 1
        # Buttresses either side, battered, with a dressed cap; the string course and the parapet.
        for s in (-1, 1):
            zc = s * (a + 0.2 * a + 2.0)
            frustum_rect(n, 1.6, 1.8, 1.1, 1.4, foot, H - 1.2, AS, cx=face - 1.1, cz=zc)
            box(n, face - 2.6, face + 0.3, H - 1.2, H - 0.6, zc - 1.8, zc + 1.8, DR, bottom=True)
        box(n, face - 0.45, face, sc, sc + 0.45, -W, W, DR, top=False, bottom=True)
        box(n, face - 0.6, face, H - 0.5, H, -W - 0.2, W + 0.2, DR, bottom=True)
        box(n, face - 0.2, face + 1.6, H, H + P, -W, W, AS, bottom=False)
        box(n, face - 0.4, face + 1.8, H + P, H + P + 0.4, -W - 0.2, W + 0.2, DR, bottom=True)
        if big:
            # Pilasters at the face's ends and an outer ring of dressed stone round the voussoirs.
            for s in (-1, 1):
                zc = s * (W - 1.1)
                box(n, face - 0.9, face, foot, H + P, zc - 1.1, zc + 1.1, DR, top=False)
                box(n, face - 1.2, face + 0.1, foot, foot + 2.2, zc - 1.4, zc + 1.4, DR)
            outer = Mesh()
            opts = [(z, y) for z, y in ellipse_arch(0.0, wall, a + 2.1 * rd + 0.1, rise + 2.1 * rd + 0.1, 23)]
            voussoirs(outer, opts, (0.0, wall - rise * 0.3), 0.0, [1.1, 1.1], [0.16, 0.16], DR, seam=0.0)
            put(n, outer, rot(ry=-90), (face, 0, 0))
        # The date stone over the keystone, lettered with the line's initials, the name and the year.
        y0 = sc + 0.6
        box(n, face - 0.2, face, y0, y0 + dh, -dw / 2 - 0.35, dw / 2 + 0.35, DR, bottom=True)
        poly(n, [(face - 0.21, y0 + 0.3, dw / 2), (face - 0.21, y0 + 0.3, -dw / 2), (face - 0.21, y0 + dh - 0.3, -dw / 2), (face - 0.21, y0 + dh - 0.3, dw / 2)],
             M["letters_portal"], (-1, 0, 0), size=(dw, dh - 0.6))
        # Wing walls: splayed 30 degrees out from the face, 26 m long, raked down to 3 m under coping.
        L = 26.0 if big else 18.0
        for s in (-1, 1):
            p = V((face, 0.0, s * W))
            d = V((-math.cos(math.radians(30)), 0.0, s * math.sin(math.radians(30))))
            # The face toward the cutting, square to the wall's run.
            out = V((-math.sin(math.radians(30)), 0.0, -s * math.cos(math.radians(30))))
            raked_wall(n, p, d, out, L, H, 3.0, 1.4, foot, AS, DR)
            for j in range(4):
                hgt = H - (H - 3.0) * j / 4
                md.cols.append(K.moved(col_box(0, L / 4, foot, hgt + 0.3, -0.75, 0.75),
                                       np.column_stack((d, UP, np.cross(d, UP))), p + d * L * j / 4 - out * 0.7))        # The headwall's top and back, closing the block behind the face.
        # The back keeps the opening, so the bore runs on through it.
        for (za, ya), (zb, yb) in zip(arch, arch[1:]):
            poly(n, [(face + 1.6, ya, za), (face + 1.6, yb, zb), (face + 1.6, H, zb), (face + 1.6, H, za)], AS, (1, 0, 0))
        for s in (-1, 1):
            poly(n, [(face + 1.6, foot, s * a), (face + 1.6, foot, s * W), (face + 1.6, H, s * W), (face + 1.6, H, s * a)], AS, (1, 0, 0))
        # The mouth: 16 m of lining, pale where the daylight reaches; its back as a lining's.
        tunnel_inside(md.unlit, a, wall, rise, 0.0, PORTAL_DEPTH, inset=0.0, niches=False)
        tunnel_outside(n, a, wall, rise, face + 1.6, PORTAL_DEPTH, M["coal"])
        # Far: the face as one slab with the opening, the parapet line, the wings as blocks.
        f = md.far
        fp = bore_profile(a, wall, rise, 8)
        farch = [(z, y) for z, y in fp if y >= wall - 1e-6]
        for (za, ya), (zb, yb) in zip(farch, farch[1:]):
            poly(f, [(face, ya, za), (face, yb, zb), (face, H + P + 0.4, zb), (face, H + P + 0.4, za)], AS, (-1, 0, 0))
        for s in (-1, 1):
            poly(f, [(face, foot, s * a), (face, foot, s * W), (face, H + P + 0.4, s * W), (face, H + P + 0.4, s * a)], AS, (-1, 0, 0))
        poly(f, [(face, H + P + 0.4, -W), (face, H + P + 0.4, W), (face + 1.6, H + P + 0.4, W), (face + 1.6, H + P + 0.4, -W)], DR, UP)
        # The opening's dark: a plate a lining length in, so the far portal is a dark mouth.
        dark = bore_profile(a, wall, rise, 8)
        poly(f, [(PORTAL_DEPTH, y, z) for z, y in dark], M["soot_l%d" % (LIGHT_STEPS - 1)], (-1, 0, 0))
        tunnel_outside(f, a, wall, rise, face + 1.6, PORTAL_DEPTH, M["coal"], n=4)
        # Hulls: the jambs, the face over the crown in chords, the buttresses, the mouth's lining.
        for s in (-1, 1):
            md.cols.append(col_box(face - 0.3, face + 1.6, foot, H + P + 0.4, *sorted((s * a, s * W))))
        cp = bore_profile(a, wall, rise, 8)
        carch = [(z, y) for z, y in cp if y >= wall - 1e-6]
        for (za, ya), (zb, yb) in zip(carch, carch[1:]):
            sec = [(za, ya), (zb, yb), (zb, H + P + 0.4), (za, H + P + 0.4)]
            cz, cy = np.mean([q[0] for q in sec]), np.mean([q[1] for q in sec])
            sec.sort(key=lambda q: math.atan2(q[1] - cy, q[0] - cz))
            md.cols.append(col_xprism(sec, face - 0.3, face + 1.6))
        for s in (-1, 1):
            zc = s * (a + 0.2 * a + 2.0)
            md.cols.append(col_box(face - 2.7, face, foot, H - 0.6, zc - 1.8, zc + 1.8))
        tunnel_cols(md, a, wall, rise, face + 1.6, PORTAL_DEPTH)
        _ = rng
        return md
    return build


# ---- the dam

def dam_section(h):
    """The non-overflow section under the crest road, (z, y): the upstream face plumb at z = 0, the
    downstream face plumb for CREST_DROP and then battered SLOPE to its toe h down."""
    return [(0.0, 0.0), (CREST_Z, 0.0), (CREST_Z, -CREST_DROP), (toe(h), -float(h)), (0.0, -float(h))]


def crest(m, x0, x1, rng, lamp=True):
    """The crest road and its works from x0 to x1: the road, an upstream parapet, the cornice on its
    corbels and the downstream parapet, coping, a lamp post at the middle."""
    # The road's surface just over the section's top, which is the same plane.
    poly(m, [(x0, 0.03, 0.6), (x1, 0.03, 0.6), (x1, 0.03, CREST_Z), (x0, 0.03, CREST_Z)], CI, UP)
    box(m, x0, x1, 0.0, 1.1, 0.0, 0.6, FO, top=False, bottom=False)
    coping(m, x0, x1, 1.1, -0.06, 0.66, FO, stone=2.5, t=0.16, rng=rng)
    box(m, x0, x1, -0.55, 0.0, CREST_Z, CREST_Z + 0.95, FO, top=False, bottom=True)
    box(m, x0, x1, 0.0, 1.1, CREST_Z + 0.35, CREST_Z + 0.9, FO, top=False)
    coping(m, x0, x1, 1.1, CREST_Z + 0.29, CREST_Z + 0.96, FO, stone=2.5, t=0.16, rng=rng)
    # Corbels under the cornice, every 1.5 m.
    for x in np.arange(x0 + 0.75, x1, 1.5):
        poly(m, [(x - 0.22, -0.55, CREST_Z + 0.85), (x + 0.22, -0.55, CREST_Z + 0.85), (x + 0.22, -1.6, CREST_Z), (x - 0.22, -1.6, CREST_Z)], FO, (0, -0.6, 1))
        for s in (-1, 1):
            poly(m, [(x + s * 0.22, -0.55, CREST_Z), (x + s * 0.22, -0.55, CREST_Z + 0.85), (x + s * 0.22, -1.6, CREST_Z)], FO, (s, 0, 0))
    if lamp:
        lamp_post(m, ((x0 + x1) / 2, 1.1, CREST_Z + 0.62), 4.6, ST, GL)


LIFT = 1.75


def face_at(y, h=None):
    """The downstream face's z at y (0 at the road, negative down)."""
    return CREST_Z if y >= -CREST_DROP else CREST_Z + SLOPE * (-y - CREST_DROP)


def face_strip(m, x0, x1, ya, yb, k, lift=0.0):
    """A strip of the downstream face from x0 to x1 between heights ya over yb, lift metres proud of it."""
    pts, ys = [], [ya]
    if ya > -CREST_DROP > yb:
        ys.append(-CREST_DROP)
    ys.append(yb)
    for y0, y1 in zip(ys, ys[1:]):
        z0, z1 = face_at(y0) + lift, face_at(y1) + lift
        out = (0.0, SLOPE if y1 < -CREST_DROP + 1e-6 and y0 <= -CREST_DROP + 1e-6 else 0.0, 1.0)
        poly(m, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z1), (x0, y1, z1)], k, out)


def dam_face(m, x0, x1, h, rng, far=False):
    """The block's downstream face: poured lifts LIFT high in panels with a dark line at each lift,
    half pilasters at the joints, rain and lime streaks from the cornice and the drains, the wet band
    and moss at the toe. far draws the pilasters only, over the section's own face."""
    WET, LIME, MOSS = M["wet"], M["lime"], M["moss"]
    lifts = np.arange(-1.0, -float(h), -LIFT).tolist() + [-float(h)]
    cols = np.linspace(x0, x1, 6)
    for ya, yb in zip(lifts, lifts[1:]) if not far else ():
        for xa, xb in zip(cols, cols[1:]):
            face_strip(m, xa, xb, ya, yb, FO, lift=rng.uniform(0.0, 0.05))
        if yb > -h + 0.5:
            face_strip(m, x0, x1, yb + 0.05, yb - 0.05, WET, lift=0.05)
    # Half pilasters at each joint, 0.6 m proud down the whole face, capped under the cornice.
    for xa, xb in ((x0, x0 + 0.9), (x1 - 0.9, x1)):
        for (ya, yb) in ((-1.0, -CREST_DROP), (-CREST_DROP, -float(h))):
            za, zb = face_at(ya), face_at(yb)
            sec = [(za, ya), (za + 0.6, ya), (zb + 0.6, yb), (zb, yb)]
            xprism(m, sec, xa, xb, FO, end=FO, ends=(True, True))
        if not far:
            face_strip(m, xa if xa > 0 else xb - 0.08, xa + 0.08 if xa > 0 else xb, -1.0, -float(h), WET, lift=0.62)
    if far:
        return
    # Streaks: dark rain runs down from the cornice, and lime white under each drain, tapering.
    for _ in range(7):
        xc = rng.uniform(x0 + 1.4, x1 - 1.4)
        w = rng.uniform(0.3, 1.0)
        n = rng.uniform(0.25, 0.7) * h
        face_strip(m, xc - w / 2, xc + w / 2, -1.1, -1.1 - n * 0.5, WET, lift=0.07)
        face_strip(m, xc - w / 4, xc + w / 4, -1.1 - n * 0.5, -1.1 - n, WET, lift=0.07)
    for y in np.arange(-8.0, -h + 2.0, -9.0):
        for xc in (-3.0, 3.0):
            face_strip(m, xc - 0.18, xc + 0.18, y - 0.2, max(y - rng.uniform(2, 5), -h + 0.5), LIME, lift=0.08)
            face_strip(m, xc - 0.12, xc + 0.12, y + 0.15, y - 0.15, M["water"], lift=0.09)
    # The wet band and moss along the toe where the spray and seepage keep it damp.
    face_strip(m, x0, x1, -float(h) + 3.0, -float(h), WET, lift=0.06)
    face_strip(m, x0, x1, -float(h) + 0.9, -float(h), MOSS, lift=0.1)


def dam_block(h):
    """A non-overflow block MOD along the crest and h deep under its road: the gravity section in
    pale board-formed concrete, the face in lifts with pilasters at the joints and streaked, joints
    open 0.1 m to the next block, the crest road with its parapets, cornice and lamp."""
    def build():
        rng = seeded("dam_block_%d" % h)
        md = Model()
        n = md.near
        x0, x1 = -MOD / 2 + 0.05, MOD / 2 - 0.05
        sec = dam_section(h)
        # The section's sides and upstream face; the downstream face is dam_face's lifts.
        body = [(0.0, 0.0), (CREST_Z - 0.1, 0.0), (CREST_Z - 0.1, -CREST_DROP), (toe(h) - 0.1, -float(h)), (0.0, -float(h))]
        xprism(n, body[::-1], x0, x1, FO, end=FO, ends=(True, True))
        dam_face(n, x0, x1, h, rng)
        crest(n, x0, x1, rng)
        f = md.far
        xprism(f, sec[::-1], -MOD / 2, MOD / 2, FO)
        dam_face(f, -MOD / 2, MOD / 2, h, rng, far=True)
        box(f, -MOD / 2, MOD / 2, 0.0, 1.1, 0.0, CREST_Z + 0.95, FO, bottom=False, sides=False)
        md.cols.append(col_xprism(sec, -MOD / 2, MOD / 2))
        md.cols.append(col_box(-MOD / 2, MOD / 2, 0.0, 1.27, -0.06, 0.66))
        md.cols.append(col_box(-MOD / 2, MOD / 2, 0.0, 1.27, CREST_Z + 0.29, CREST_Z + 0.96))
        return md
    return build

def ogee(h, crest_y=-8.0, head=6.0, n=14):
    """The spillway's overflow face (z, y): an ogee from its crest falling as y = -0.5 z^1.85 / H^0.85
    until its slope meets the dam's batter, then straight to a bucket that turns the jet out over the
    apron h under the road."""
    pts = [(-1.6, crest_y - 0.9), (-0.8, crest_y - 0.2), (0.0, crest_y)]
    z = 0.0
    while True:
        z += 0.9
        y = crest_y - 0.5 * z ** 1.85 / head ** 0.85
        slope = 0.5 * 1.85 * z ** 0.85 / head ** 0.85
        pts.append((z, y))
        if slope >= 1.0 / SLOPE or len(pts) > n:
            break
    zt, yt = pts[-1]
    r = 6.0
    # The bucket: an arc tangent to the batter, through its lowest point and up 15 degrees to the lip.
    bucket_y = -float(h) + r * (1.0 - 0.6) + 0.5
    zb = zt + (yt - bucket_y) * SLOPE
    pts.append((zb, bucket_y))
    cz, cy = zb + 0.8 * r, bucket_y + 0.6 * r
    for th in np.linspace(math.radians(216.87), math.radians(285.0), 6)[1:]:
        pts.append((cz + r * math.cos(th), cy + r * math.sin(th)))
    return pts


def dam_spillway(h):
    """A spillway bay MOD along the crest and h deep: half piers either side with rounded upstream
    noses, a vertical-lift gate between them raised 0.9 m off the ogee crest, the ogee face falling to
    a bucket with white water on it from crest to apron, the stilling basin between training walls,
    the road bridge on the piers and the gate-hoist house over the bay."""
    def build():
        rng = seeded("dam_spillway_%d" % h)
        md = Model()
        n = md.near
        hx = MOD / 2
        pw = 1.5
        face = ogee(h)
        zend = face[-1][0]
        # The body: the ogee surface across the gate bay, its underside closed at the base.
        g0, g1 = -hx + pw, hx - pw
        for (za, ya), (zb, yb) in zip(face, face[1:]):
            up = (0, zb - za, -(yb - ya))
            poly(n, [(g0, ya, za), (g1, ya, za), (g1, yb, zb), (g0, yb, zb)], FO, up)
            # White water: a sheet just over the face from the crest to the bucket's lip.
            if za >= -0.01:
                poly(n, [(g0 + 0.1, ya + 0.25, za), (g1 - 0.1, ya + 0.25, za), (g1 - 0.1, yb + 0.25, zb), (g0 + 0.1, yb + 0.25, zb)], M["foam"], up)
        # The upstream face under the crest, down to the foot.
        poly(n, [(g0, face[0][1], face[0][0]), (g1, face[0][1], face[0][0]), (g1, -float(h), face[0][0]), (g0, -float(h), face[0][0])], FO, (0, 0, -1))
        # Spray thrown off the bucket's lip: low mounds of foam over a churned pool.
        ly = face[-1][1]
        for i in range(5):
            x = g0 + (g1 - g0) * (i + 0.5) / 5
            cylinder(n, x, zend + 3.0 + rng.uniform(-1, 1), rng.uniform(1.8, 2.6), ly - 1.0, ly + rng.uniform(0.6, 1.8), 7,
                     M["foam"], top=M["foam"], cone=rng.uniform(0.8, 1.6))
        # The stilling basin: a foam apron 30 m long between training walls on the half piers, closed by
        # an end sill the white water breaks over.
        BL = 30.0
        poly(n, [(-hx, ly - 1.0, zend), (hx, ly - 1.0, zend), (hx, ly - 1.0, zend + BL), (-hx, ly - 1.0, zend + BL)], M["foam"], UP)
        for s in (-1, 1):
            xa, xb = sorted((s * hx, s * (hx - pw / 2)))
            box(n, xa, xb, ly - 1.0, ly + 6.0, zend, zend + BL, FO, bottom=False)
            face_strip_x = xb if s > 0 else xa
            poly(n, [(face_strip_x, ly - 1.0, zend), (face_strip_x, ly - 1.0, zend + BL), (face_strip_x, ly + 1.2, zend + BL), (face_strip_x, ly + 1.2, zend)],
                 M["wet"], (-s, 0, 0))
        box(n, -hx + pw / 2, hx - pw / 2, ly - 1.0, ly + 0.9, zend + BL - 2.0, zend + BL, FO)
        poly(n, [(-hx + pw / 2, ly + 0.95, zend + BL - 2.2), (hx - pw / 2, ly + 0.95, zend + BL - 2.2), (hx - pw / 2, ly - 0.5, zend + BL + 1.5), (-hx + pw / 2, ly - 0.5, zend + BL + 1.5)],
             M["foam"], (0, 1, 1))
        # The piers: a section from the rounded nose upstream to the bucket, extruded over each half pier,
        # its foot sunk into the body under the face.
        sec = [(-4.5, -float(h) * 0.3), (-4.5, 2.0), (6.0, 2.0), (zend, ly + 3.0), (zend, ly - 1.0)]
        for s in (-1, 1):
            xa, xb = sorted((s * hx, s * (hx - pw)))
            for (za, ya), (zb, yb) in zip(sec, sec[1:] + sec[:1]):
                mid = ((za + zb) / 2, (ya + yb) / 2)
                cz, cy = np.mean([q[0] for q in sec]), np.mean([q[1] for q in sec])
                poly(n, [(xa, ya, za), (xb, ya, za), (xb, yb, zb), (xa, yb, zb)], FO, (0, mid[1] - cy, mid[0] - cz))
            for x, o in ((xa, -1), (xb, 1)):
                poly(n, [(x, y, z) for z, y in sec], FO, (o, 0, 0))
            # The nose: a quarter round upstream of z = -4.5, the next bay's half pier the other quarter.
            r = pw
            ts = np.linspace(0, math.pi / 2, 7)
            ring = [(s * (hx - r * math.sin(t)), -4.5 - r * math.cos(t)) for t in ts]
            for i in range(6):
                (xxa, za), (xxb, zb_) = ring[i], ring[i + 1]
                tm = (ts[i] + ts[i + 1]) / 2
                poly(n, [(xxa, -float(h) * 0.3, za), (xxb, -float(h) * 0.3, zb_), (xxb, 2.0, zb_), (xxa, 2.0, za)], FO,
                     (-s * math.sin(tm), 0, -math.cos(tm)))
            poly(n, [(s * hx, 2.0, -4.5)] + [(x, 2.0, z) for x, z in ring], FO, UP)
            # The gate slot: a dark groove up the pier's inner face.
            inner = xa if s > 0 else xb
            poly(n, [(inner - s * 0.02, -8.0, -0.9), (inner - s * 0.02, -8.0, -0.3), (inner - s * 0.02, 2.0, -0.3), (inner - s * 0.02, 2.0, -0.9)], M["water"], (-s, 0, 0))
        # The gate: a riveted steel leaf in its guides, raised off the crest so water jets under it.
        gate_lo = -8.0 + 0.9
        box(n, g0 + 0.05, g1 - 0.05, gate_lo, gate_lo + 7.6, -0.85, -0.35, M["rust"], bottom=True)
        for y in np.arange(gate_lo + 0.9, gate_lo + 7.6, 1.5):
            box(n, g0 + 0.05, g1 - 0.05, y, y + 0.18, -0.95, -0.85, ST)
        # The jet's sheet under the leaf.
        poly(n, [(g0 + 0.1, gate_lo - 0.05, -0.35), (g1 - 0.1, gate_lo - 0.05, -0.35), (g1 - 0.1, -8.0 + 0.2, 0.5), (g0 + 0.1, -8.0 + 0.2, 0.5)], M["foam"], (0, 1, 1))
        # The road bridge on the piers, its parapets and cornice, and the hoist house over the gate.
        box(n, -hx + 0.05, hx - 0.05, -1.0, 0.0, 0.0, CREST_Z + 0.95, FO, top=False, bottom=True)
        crest(n, -hx + 0.05, hx - 0.05, rng, lamp=False)
        hy0, hy1 = 2.0, 6.4
        box(n, -hx + 0.3, hx - 0.3, hy0, hy1, -3.6, -0.2, BRK, top=False)
        for x in (-4.0, 0.0, 4.0):
            window(n, (x, 4.2, -3.6), (0, 0, -1), 1.4, 2.2, M["trim_white"], GL, panes=(2, 3))
            window(n, (x, 4.2, -0.2), (0, 0, 1), 1.4, 2.2, M["trim_white"], GL, panes=(2, 3))
        A.ridge_roof(n, -hx + 0.3, hx - 0.3, 1.7, hy1, hy1 + 1.4, M["slate"], over=0.35, ends=BRK, zc=-1.9)
        f = md.far
        fface = face[::3] + [face[-1]]
        for (za, ya), (zb, yb) in zip(fface, fface[1:]):
            poly(f, [(-hx, ya, za), (hx, ya, za), (hx, yb, zb), (-hx, yb, zb)], M["foam"], UP)
        box(f, -hx, hx, -1.0, 1.1, 0.0, CREST_Z + 0.95, FO, bottom=True)
        box(f, -hx + 0.3, hx - 0.3, hy0, hy1 + 1.4, -3.6, -0.2, BRK)
        for s in (-1, 1):
            xa, xb = sorted((s * hx, s * (hx - pw)))
            box(f, xa, xb, -float(h), 2.0, -6.0, zend, FO, top=True)
            xa, xb = sorted((s * hx, s * (hx - pw / 2)))
            box(f, xa, xb, ly - 1.0, ly + 6.0, zend, zend + 30.0, FO)
        poly(f, [(-hx, ly - 1.0, zend), (hx, ly - 1.0, zend), (hx, ly - 1.0, zend + 30.0), (-hx, ly - 1.0, zend + 30.0)], M["foam"], UP)
        # Hulls: the body under the face, the piers, the bridge and the hoist house.
        cs = [(z, y) for z, y in face]
        for (za, ya), (zb, yb) in zip(cs[::2], cs[2::2] + [cs[-1]]):
            if zb <= za:
                continue
            sec = [(za, ya), (zb, yb), (zb, -float(h)), (za, -float(h))]
            cz, cy = np.mean([q[0] for q in sec]), np.mean([q[1] for q in sec])
            sec.sort(key=lambda q: math.atan2(q[1] - cy, q[0] - cz))
            md.cols.append(col_xprism(sec, -hx, hx))
        for s in (-1, 1):
            xa, xb = sorted((s * hx, s * (hx - pw)))
            md.cols.append(col_box(xa, xb, -float(h) * 0.3, 2.0, -6.0, zend))
            md.cols.append(col_box(*sorted((s * hx, s * (hx - pw / 2))), ly - 1.0, ly + 6.0, zend, zend + 30.0))
        md.cols.append(col_box(-hx, hx, -1.0, 1.27, -0.06, CREST_Z + 0.96))
        md.cols.append(col_box(-hx + 0.3, hx - 0.3, hy0, hy1 + 1.4, -3.6, -0.2))
        return md
    return build


def dam_abutment():
    """The dam's end against the valley side, a block 50 m deep: the crest road runs on between two
    stepped pylons 9 m tall with lanterns, the parapets end on them, the body keys into the rock behind
    (-X), and a stair runs down the face to the inspection gallery's door at the toe."""
    rng = seeded("dam_abutment")
    md = Model()
    n = md.near
    x0, x1 = -MOD / 2, MOD / 2 - 0.05
    h = 50
    sec = dam_section(h)
    body = [(0.0, 0.0), (CREST_Z - 0.1, 0.0), (CREST_Z - 0.1, -CREST_DROP), (toe(h) - 0.1, -float(h)), (0.0, -float(h))]
    xprism(n, body[::-1], x0, x1, FO, end=FO, ends=(True, False))
    dam_face(n, x0, x1, h, rng)
    crest(n, x0 + 5.0, x1, rng, lamp=False)
    # The stair down the face from the road to the gallery's door at the toe, a flight of steps
    # on the batter with a handrail, beside the abutment's rock.
    sx0, sx1 = x0 + 1.2, x0 + 2.6
    for y in np.arange(-CREST_DROP, -h + 0.6, -0.6):
        z = face_at(y)
        box(n, sx0, sx1, y - 0.6, y, z, z + 0.62 + SLOPE * 0.6, FO, bottom=False)
    for y in np.arange(-1.0, -CREST_DROP, -0.6):
        box(n, sx0, sx1, y - 0.6, y, CREST_Z, CREST_Z + 0.9, FO, bottom=False)
    railing(n, (sx1, -1.0, CREST_Z + 0.9), (sx1, -CREST_DROP, CREST_Z + 0.9), 1.0, ST, gap=1.2)
    railing(n, (sx1, -CREST_DROP, CREST_Z + 0.9), (sx1, -h + 3.0, toe(h - 3.0) + 0.9), 1.0, ST, gap=1.6)
    # The inspection gallery's portal at the toe: a block out of the face with a steel door.
    gz = toe(h)
    box(n, x0 + 0.6, x0 + 4.6, -float(h), -h + 4.2, gz - 3.0, gz + 1.4, FO, bottom=False)
    box(n, x0 + 0.4, x0 + 4.8, -h + 4.2, -h + 4.6, gz - 3.0, gz + 1.6, FO, bottom=True)
    door(n, (x0 + 2.6, -float(h), gz + 1.4), (0, 0, 1), 1.4, 2.4, M["rust"], FO)
    poly(n, [(x0, 0.0, 0.6), (x0 + 5.0, 0.0, 0.6), (x0 + 5.0, 0.0, CREST_Z), (x0, 0.0, CREST_Z)], CI, UP)
    for zc in (-0.4, CREST_Z + 0.8):
        for i, (w, y0, y1) in enumerate(((1.5, 0.0, 5.0), (1.25, 5.0, 7.6), (0.95, 7.6, 9.2))):
            box(n, x0 + 3.2 - w, x0 + 3.2 + w, y0, y1, zc - w, zc + w, FO, top=(i == 2))
            box(n, x0 + 3.2 - w - 0.12, x0 + 3.2 + w + 0.12, y1 - 0.3, y1, zc - w - 0.12, zc + w + 0.12, FO, top=False, bottom=True)
        lamp_post(n, (x0 + 3.2, 9.2, zc), 1.4, ST, GL)
        # A recessed panel on the pylon's road face, with the year.
        s = 1 if zc < 1 else -1
        poly(n, [(x0 + 2.2, 2.0, zc + s * 1.52), (x0 + 4.2, 2.0, zc + s * 1.52), (x0 + 4.2, 3.4, zc + s * 1.52), (x0 + 2.2, 3.4, zc + s * 1.52)],
             M["letters_dam"], (0, 0, s), size=(2.0, 1.4))
    f = md.far
    xprism(f, sec[::-1], x0, x1, FO, end=FO, ends=(True, False))
    for zc in (-0.4, CREST_Z + 0.8):
        box(f, x0 + 1.7, x0 + 4.7, 0.0, 9.2, zc - 1.5, zc + 1.5, FO)
    md.cols.append(col_xprism(sec, x0, x1))
    for zc in (-0.4, CREST_Z + 0.8):
        md.cols.append(col_box(x0 + 1.7, x0 + 4.7, 0.0, 9.2, zc - 1.5, zc + 1.5))
    return md


def dam_intake():
    """The intake tower in the lake 18 m upstream of the dam's face: a square shaft with corner
    pilasters and trash-rack bays, 60 m from its footing to the road level, the gatehouse over it with
    arched windows and a hipped roof, and the footbridge to the crest."""
    md = Model()
    n = md.near
    zc, hs, foot = -18.0, 4.5, -60.0
    box(n, -hs, hs, foot, 0.0, zc - hs, zc + hs, FO, top=False)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box(n, *sorted((sx * (hs - 0.6), sx * (hs + 0.25))), foot, 0.4, *sorted((zc + sz * (hs - 0.6), zc + sz * (hs + 0.25))), FO)
    for s in (-1, 1):
        for y in np.arange(-6.0, foot + 4.0, -10.0):
            obox(n, (0, y, zc + s * hs), (0, 0, s), -2.4, 2.4, -3.0, 0.0, -0.3, 0.02, M["water"])
            for x in np.arange(-2.2, 2.3, 0.4):
                obox(n, (x, y, zc + s * hs), (0, 0, s), -0.04, 0.04, -3.0, 0.0, 0.0, 0.08, M["rust"])
    gh = 5.5
    box(n, -hs - 0.5, hs + 0.5, 0.0, gh, zc - hs - 0.5, zc + hs + 0.5, FO, top=False)
    box(n, -hs - 0.8, hs + 0.8, gh, gh + 0.5, zc - hs - 0.8, zc + hs + 0.8, FO, bottom=True)
    for s in (-1, 1):
        for x in (-2.2, 2.2):
            window(n, (x, 2.9, zc + s * (hs + 0.5)), (0, 0, s), 1.2, 2.6, M["trim_white"], GL, panes=(2, 3))
        for z in (zc - 2.2, zc + 2.2):
            window(n, (s * (hs + 0.5), 2.9, z), (s, 0, 0), 1.2, 2.6, M["trim_white"], GL, panes=(2, 3))
    door(n, (0, 0, zc + hs + 0.5), (0, 0, 1), 1.6, 2.6, M["door_green"], M["trim_white"])
    # A hipped roof of slate.
    r0, r1, ry0, ry1 = hs + 1.1, 0.6, gh + 0.5, gh + 3.6
    frustum_rect(n, r0, r0, r1, r1, ry0, ry1, M["slate"], cz=zc, top=M["slate"])
    # The footbridge on a steel girder to the crest's upstream parapet.
    box(n, -1.4, 1.4, -0.9, 0.0, zc + hs + 0.5, 0.0, ST, bottom=True)
    poly(n, [(-1.3, 0.01, zc + hs + 0.5), (1.3, 0.01, zc + hs + 0.5), (1.3, 0.01, 0.0), (-1.3, 0.01, 0.0)], CI, UP)
    for s in (-1, 1):
        railing(n, (s * 1.3, 0.0, zc + hs + 0.5), (s * 1.3, 0.0, 0.0), 1.1, ST)
    f = md.far
    box(f, -hs, hs, foot, gh + 0.5, zc - hs, zc + hs, FO)
    frustum_rect(f, r0, r0, r1, r1, ry0, ry1, M["slate"], cz=zc, top=M["slate"])
    md.cols += [col_box(-hs - 0.8, hs + 0.8, foot, gh + 3.6, zc - hs - 0.8, zc + hs + 0.8), col_box(-1.4, 1.4, -0.9, 1.2, zc + hs + 0.5, 0.0)]
    return md


# ---- the works: destructibles with wrecks and far stand-ins

def hydro_powerhouse():
    """The dam's powerhouse at the toe: a concrete hall 48 m by 20 m and 17 m to its parapet, tall
    round-headed windows between pilasters, a flat roof with a skylight monitor, three penstocks
    rising from its back (-Z) into the dam's face, and three tailrace arches at its front over the
    outlet channel."""
    rng = seeded("hydro_powerhouse")
    md = Model()
    n = md.near
    hx, z0, z1, E = 24.0, 0.0, 20.0, 17.0
    box(n, -hx, hx, 0.0, E, z0, z1, FO, top=False)
    box(n, -hx - 0.3, hx + 0.3, E, E + 0.9, z0 - 0.3, z1 + 0.3, FO, top=True, bottom=True)
    poly(n, [(-hx, E - 0.01, z0), (hx, E - 0.01, z0), (hx, E - 0.01, z1), (-hx, E - 0.01, z1)], M["tarpaper"], UP)
    box(n, -16.0, 16.0, E + 0.9, E + 2.6, 7.0, 13.0, GL, top=False)
    box(n, -16.3, 16.3, E + 2.6, E + 2.9, 6.7, 13.3, ST, bottom=True)
    # Pilasters and round-headed windows on the long walls and the ends.
    for s, z in ((1, z1), (-1, z0)):
        for x in np.arange(-hx, hx + 0.1, 6.0):
            box(n, x - 0.6, x + 0.6, 0.0, E, *sorted((z, z + s * 0.45)), FO, top=False)
        for x in np.arange(-hx + 3.0, hx, 6.0):
            if s < 0 and abs(x) < 10:
                continue
            window(n, (x, 8.6, z), (0, 0, s), 3.0, 9.0, ST, GL, panes=(3, 6))
            # The round head over the window: a fan of glass and its archivolt.
            for i in range(6):
                t0, t1 = math.pi * i / 6, math.pi * (i + 1) / 6
                pa = (x + 1.5 * math.cos(t0), 13.1 + 1.5 * math.sin(t0), z + s * 0.01)
                pb = (x + 1.5 * math.cos(t1), 13.1 + 1.5 * math.sin(t1), z + s * 0.01)
                poly(n, [(x, 13.1, z + s * 0.01), pa, pb], GL, (0, 0, s))
                qa = (x + 1.85 * math.cos(t0), 13.1 + 1.85 * math.sin(t0))
                qb = (x + 1.85 * math.cos(t1), 13.1 + 1.85 * math.sin(t1))
                poly(n, [(pa[0], pa[1], z + s * 0.12), (pb[0], pb[1], z + s * 0.12), (qb[0], qb[1], z + s * 0.12), (qa[0], qa[1], z + s * 0.12)], FO, (0, 0, s))
    for s in (-1, 1):
        for z in (5.0, 15.0):
            window(n, (s * hx, 8.6, z), (s, 0, 0), 3.0, 9.0, ST, GL, panes=(3, 6))
        door(n, (s * hx, 0.0, 10.0), (s, 0, 0), 4.0, 5.0, M["oxide"], ST)
    # Tailrace: three arches at the foot of the front wall and the walled outlet channel with its water.
    for x in (-12.0, 0.0, 12.0):
        poly(n, [(x - 3.5, -2.0, z1 + 0.02), (x + 3.5, -2.0, z1 + 0.02), (x + 3.5, 2.2, z1 + 0.02), (x - 3.5, 2.2, z1 + 0.02)], M["water"], (0, 0, 1))
        box(n, x - 3.9, x + 3.9, 2.2, 3.0, z1, z1 + 0.5, FO, bottom=True)
    for s in (-1, 1):
        box(n, s * 19.0 - 0.6, s * 19.0 + 0.6, -2.0, 1.2, z1, z1 + 22.0, FO)
    # The sill the tailrace spills over, closing the channel at its end.
    box(n, -19.6, 19.6, -2.0, 0.3, z1 + 22.0, z1 + 23.0, FO)
    poly(n, [(-18.4, -0.6, z1), (18.4, -0.6, z1), (18.4, -0.6, z1 + 22.0), (-18.4, -0.6, z1 + 22.0)], M["race"], UP)
    poly(n, [(-18.4, -0.55, z1), (18.4, -0.55, z1), (18.4, -0.55, z1 + 6.0), (-18.4, -0.55, z1 + 6.0)], M["foam"], UP)
    # Penstocks: riveted steel pipes 3.2 m across from the back wall up into the dam's face, ringed
    # every 4 m, each entering through an anchor block. The house stands 4 m off the toe.
    d = V((0.0, PIPE_IN[0] - 10.0, PIPE_IN[1]))
    d /= np.linalg.norm(d)
    for x in (-12.0, 0.0, 12.0):
        box(n, x - 2.6, x + 2.6, PIPE_IN[0] - 3.0, PIPE_IN[0] + 3.0, PIPE_IN[1] - 2.0, PIPE_IN[1] + 3.2, FO, bottom=True)
    for x in (-12.0, 0.0, 12.0):
        p = V((x, 10.0, z0))
        pipe = Mesh()
        cylinder(pipe, 0, 0, 1.6, 0.0, PIPE_L, 12, ST)
        for y in np.arange(2.0, PIPE_L - 3.0, 4.0):
            cylinder(pipe, 0, 0, 1.72, y, y + 0.3, 12, M["rust"])
        R = np.column_stack((V((1, 0, 0)), d, np.cross(V((1, 0, 0)), d)))
        put(n, pipe, R, p)
        box(n, x - 2.2, x + 2.2, 0.0, 10.5, z0 - 3.5, z0, FO)
    f = md.far
    box(f, -hx, hx, 0.0, E + 0.9, z0, z1, FO)
    box(f, -16.0, 16.0, E + 0.9, E + 2.9, 7.0, 13.0, GL, bottom=False)
    for s in (-1, 1):
        for x in np.arange(-hx + 3.0, hx, 6.0):
            poly(f, [(x - 1.5, 4.1, z1 + 0.02), (x + 1.5, 4.1, z1 + 0.02), (x + 1.5, 14.6, z1 + 0.02), (x - 1.5, 14.6, z1 + 0.02)], GL, (0, 0, 1))
    for x in (-12.0, 0.0, 12.0):
        put(f, moved(_far_pipe(), np.column_stack((V((1, 0, 0)), d, np.cross(V((1, 0, 0)), d)))), None, (x, 10.0, z0))
    poly(f, [(-18.4, -0.6, z1), (18.4, -0.6, z1), (18.4, -0.6, z1 + 22.0), (-18.4, -0.6, z1 + 22.0)], M["race"], UP)
    md.cols.append(col_box(-hx, hx, 0.0, E + 2.9, z0, z1))
    for x in (-12.0, 0.0, 12.0):
        md.cols.append(moved(col_cyl(0, 0, 1.7, 0.0, PIPE_L, n=8), np.column_stack((V((1, 0, 0)), d, np.cross(V((1, 0, 0)), d))), (x, 10.0, z0)))
    # The wreck: the hall burnt to broken walls, the roof down, the penstocks broken off and lying.
    burnt_hall(md, (-hx, hx, z0, z1), E, FO, M["tarpaper"], rng)
    W = md.wreck
    for i, x in enumerate((-12.0, 0.0, 12.0)):
        stub = Mesh()
        cylinder(stub, 0, 0, 1.6, 0.0, 6.0 + 3.0 * i, 12, ST, top=CH)
        put(W, stub, np.column_stack((V((1, 0, 0)), d, np.cross(V((1, 0, 0)), d))), (x, 10.0, z0))
        lying = Mesh()
        cylinder(lying, 0, 0, 1.6, 0.0, 12.0, 12, ST, top=CH, bottom=CH)
        put(W, A.lay(lying, rot(rz=-90, ry=rng.uniform(70, 110)), (x + rng.uniform(-3, 3), 0, -6.0 + rng.uniform(-2, 2)), sink=0.3))
    box(W, -18.4, 18.4, -0.6, -0.6, z1, z1 + 22.0, M["race"], sides=False)
    md.wreck_cols.append(col_box(-hx, hx, 0.0, 4.0, z0, z1))
    return md


# The penstocks' entry into the dam's face (height, z) in the powerhouse's frame, its toe 4 m behind
# the back wall, and their length from the back wall on into the face.
PIPE_IN = (30.0, -4.0 - SLOPE * 30.0)
PIPE_L = float(np.hypot(PIPE_IN[0] - 10.0, PIPE_IN[1])) + 1.5


def _far_pipe():
    m = Mesh()
    cylinder(m, 0, 0, 1.6, 0.0, PIPE_L, 6, ST)
    return m


def burnt_hall(md, rect, H, wk, rk, rng):
    """A masonry or concrete hall burnt out (coal_town's burnt_masonry), its far plate."""
    A.burnt_masonry(md, rect, H, wk, rk, rng, far_h=H * 0.35)


def transformer(m, cx, cz, k):
    """A 1930s outdoor transformer: a tank 3 by 2.2 m on a plinth, radiator fins either side, three
    porcelain bushings on its lid and a conservator drum."""
    box(m, cx - 1.9, cx + 1.9, 0.0, 0.5, cz - 1.5, cz + 1.5, CO, bottom=False)
    box(m, cx - 1.5, cx + 1.5, 0.5, 3.6, cz - 1.1, cz + 1.1, k)
    for s in (-1, 1):
        for i in range(7):
            x = cx - 1.2 + i * 0.4
            box(m, x - 0.05, x + 0.05, 0.9, 3.2, *sorted((cz + s * 1.1, cz + s * 1.75)), k)
    for i in (-1, 0, 1):
        x = cx + i * 0.9
        for j in range(4):
            cylinder(m, x, cz, 0.22 - 0.03 * (j % 2), 3.6 + j * 0.3, 3.9 + j * 0.3, 8, M["porcelain"])
        cylinder(m, x, cz, 0.05, 4.8, 5.2, 4, ST, top=ST)
    A.drum_x(m, cx - 1.2, cx + 1.2, 4.2, cz - 0.7, 0.4, k)


def switch_rack(m, x0, x1, z, h, k):
    """A steel lattice gantry from x0 to x1 at z: two lattice columns and a lattice beam h up, with
    strings of insulators hanging from it."""
    for x in (x0, x1):
        for sx in (-0.5, 0.5):
            for sz in (-0.5, 0.5):
                beam(m, (x + sx, 0.0, z + sz), (x + sx * 0.6, h, z + sz * 0.6), k, 0.12)
        for y in np.arange(1.5, h, 1.5):
            for (ax, az), (bx, bz) in (((-0.5, -0.5), (0.5, 0.5)), ((0.5, -0.5), (-0.5, 0.5))):
                beam(m, (x + ax, y - 1.5, z + az), (x + bx, y, z + bz), k, 0.06)
    for sz in (-0.5, 0.5):
        beam(m, (x0, h, z + sz), (x1, h, z + sz), k, 0.14)
        beam(m, (x0, h - 1.0, z + sz), (x1, h - 1.0, z + sz), k, 0.1)
    n = int((x1 - x0) / 1.2)
    for i in range(n):
        xa, xb = x0 + (x1 - x0) * i / n, x0 + (x1 - x0) * (i + 1) / n
        for sz in (-0.5, 0.5):
            beam(m, (xa, h - (1.0 if i % 2 else 0.0), z + sz), (xb, h - (0.0 if i % 2 else 1.0), z + sz), k, 0.06)
    for x in np.linspace(x0 + 1.5, x1 - 1.5, 3):
        for j in range(4):
            cylinder(m, x, z, 0.17, h - 1.0 - 0.32 * (j + 1), h - 1.0 - 0.32 * j - 0.06, 6, M["porcelain"])


def fence(m, rect, k, h=2.2, gap=3.0, gate=None):
    """A wire fence round rect: posts every gap metres, a top rail and three strands, and a gate gap."""
    for p, q, out in K.sides(rect):
        p, q = V(p), V(q)
        L = np.linalg.norm(q - p)
        nseg = max(1, int(round(L / gap)))
        for i in range(nseg + 1):
            a = p + (q - p) * i / nseg
            beam(m, a, a + UP * h, k, 0.08)
        for y, t in ((h, 0.06), (h * 0.66, 0.02), (h * 0.33, 0.02), (h + 0.3, 0.015)):
            beam(m, p + UP * y, q + UP * y, k, t)


def transformer_yard():
    """The dam's switchyard, 34 by 22 m: a gravel pad, three transformers in a row, two switch racks
    behind them, a brick control kiosk, a wire fence with a gate."""
    rng = seeded("transformer_yard")
    md = Model()
    n = md.near
    rect = (-17.0, 17.0, -11.0, 11.0)
    poly(n, [(-17.5, 0.04, -11.5), (17.5, 0.04, -11.5), (17.5, 0.04, 11.5), (-17.5, 0.04, 11.5)], M["yard"], UP)
    for x in (-9.0, 0.0, 9.0):
        transformer(n, x, 3.5, M["tank_green"])
    switch_rack(n, -14.0, 14.0, -5.0, 9.5, GV)
    box(n, 11.5, 16.0, 0.0, 3.6, 6.0, 10.0, BRK, top=False)
    A.ridge_roof(n, 11.5, 16.0, 2.0, 3.6, 4.6, M["slate"], over=0.3, ends=BRK, zc=8.0)
    door(n, (11.5, 0.0, 8.0), (-1, 0, 0), 1.0, 2.2, M["door_green"], M["trim_white"])
    window(n, (13.75, 2.0, 10.0), (0, 0, 1), 1.0, 1.2, M["trim_white"], GL)
    fence(n, rect, GV)
    f = md.far
    poly(f, [(-17.5, 0.04, -11.5), (17.5, 0.04, -11.5), (17.5, 0.04, 11.5), (-17.5, 0.04, 11.5)], M["yard"], UP)
    for x in (-9.0, 0.0, 9.0):
        box(f, x - 1.75, x + 1.75, 0.0, 4.5, 2.4, 4.6, M["tank_green"])
    box(f, -14.5, 14.5, 8.5, 9.5, -5.5, -4.5, GV, top=True, bottom=True)
    for x in (-14.0, 14.0):
        box(f, x - 0.5, x + 0.5, 0.0, 9.5, -5.5, -4.5, GV, top=False)
    box(f, 11.5, 16.0, 0.0, 4.6, 6.0, 10.0, BRK)
    for x in (-9.0, 0.0, 9.0):
        md.cols.append(col_box(x - 1.9, x + 1.9, 0.0, 5.2, 1.8, 5.2))
    for x in (-14.0, 14.0):
        md.cols.append(col_box(x - 0.6, x + 0.6, 0.0, 9.5, -5.6, -4.4))
    md.cols += [col_box(-14.0, 14.0, 8.4, 9.6, -5.6, -4.4), col_box(11.5, 16.0, 0.0, 4.6, 6.0, 10.0)]
    # The wreck: tanks burst and burnt, the gantry fallen across the yard, the kiosk burnt out.
    W = md.wreck
    A.scorch(W, rect, s=1.1)
    for i, x in enumerate((-9.0, 0.0, 9.0)):
        t = Mesh()
        transformer(t, 0.0, 0.0, CH if i != 1 else M["tank_green"])
        put(W, A.lay(t, rot(rz=rng.uniform(-14, 14), rx=rng.uniform(-10, 10)), (x, 0, 3.5), sink=0.3))
        A.heap(W, CH, x + 2.0, 6.0, 1.8, 0.6, rng)
    g = Mesh()
    switch_rack(g, -14.0, 14.0, 0.0, 9.5, GV)
    put(W, g, rot(rx=-82), (0.0, 0.6, -5.0))
    fence(W, rect, GV)
    A.broken_wall(W, (11.5, 0, 6.0), (16.0, 0, 6.0), V((0, 0, -1)), 3.6, rng, BRK)
    A.broken_wall(W, (16.0, 0, 10.0), (11.5, 0, 10.0), V((0, 0, 1)), 3.6, rng, BRK)
    md.debris += scatter(rng, rect, [GV, CH, M["tank_green"]], 8, big=1.3)
    F = md.wreck_far
    A.scorch(F, rect, n=8)
    for x in (-9.0, 0.0, 9.0):
        box(F, x - 1.6, x + 1.6, 0.0, 3.2, 2.4, 4.6, CH)
    box(F, -14.0, 14.0, 0.0, 1.0, -6.0, 4.0, GV)
    md.wreck_cols += [col_box(x - 1.9, x + 1.9, 0.0, 3.6, 1.8, 5.2) for x in (-9.0, 0.0, 9.0)]
    return md


# A pylon's conductor points in its frame, as (x, y, z): the line runs along X.
PYLON_WIRES = [(0.0, 34.0, 0.0)] + [(0.0, y, s * w) for y, w in ((30.0, 4.2), (25.0, 5.6), (20.0, 4.2)) for s in (-1, 1)]


def pylon_tower(m, k, h=32.0, base=3.6, top=0.9, waist=24.0):
    """A square lattice tower: four battered legs, horizontal struts and X bracing on every face in
    panels that shorten as it narrows, three pairs of cross-arms and an earth-wire peak."""
    def half(y):
        if y <= waist:
            return base + (top + 0.5 - base) * y / waist
        return top + 0.5 + (top - top - 0.5) * (y - waist) / (h - waist)
    levels = [0.0]
    y = 0.0
    while y < h - 0.1:
        y = min(h, y + max(1.6, half(y) * 1.1))
        levels.append(y)
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for sx, sz in corners:
        for ya, yb in zip(levels, levels[1:]):
            beam(m, (sx * half(ya), ya, sz * half(ya)), (sx * half(yb), yb, sz * half(yb)), k, 0.22)
    for i in range(4):
        (ax, az), (bx, bz) = corners[i], corners[(i + 1) % 4]
        for ya, yb in zip(levels, levels[1:]):
            ha, hb = half(ya), half(yb)
            beam(m, (ax * hb, yb, az * hb), (bx * hb, yb, bz * hb), k, 0.12)
            beam(m, (ax * ha, ya, az * ha), (bx * hb, yb, bz * hb), k, 0.08)
            beam(m, (bx * ha, ya, bz * ha), (ax * hb, yb, az * hb), k, 0.08)
    for y, w in ((30.0, 4.2), (25.0, 5.6), (20.0, 4.2)):
        hw_ = half(y)
        for s in (-1, 1):
            for sx in (-1, 1):
                beam(m, (sx * hw_, y, s * hw_), (sx * 0.15, y, s * w), k, 0.12)
                beam(m, (sx * hw_, y + 1.6, s * hw_), (0.0, y, s * w), k, 0.08)
            for j in range(5):
                cylinder(m, 0.0, s * w, 0.2, y - 0.35 * (j + 1), y - 0.35 * j - 0.08, 6, M["porcelain"])
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(m, (sx * half(h), h, sz * half(h)), (0.0, h + 2.0, 0.0), k, 0.1)
    for sx, sz in corners:
        box(m, sx * base - 0.6, sx * base + 0.6, -0.3, 0.5, sz * base - 0.6, sz * base + 0.6, CO, bottom=False)


def pylon():
    """A 1930s steel lattice transmission tower 32 m to its top arm, three arms a side for a double
    circuit, an earth-wire peak at 34 m. PYLON_WIRES are its conductor points; the wires are the
    placer's. The wreck: buckled at 9 m, its top lying along the line."""
    rng = seeded("pylon")
    md = Model()
    pylon_tower(md.near, GV)
    f = md.far
    frustum_rect(f, 3.6, 3.6, 0.9, 0.9, 0.0, 34.0, GV)
    for y, w in ((30.0, 4.2), (25.0, 5.6), (20.0, 4.2)):
        box(f, -0.3, 0.3, y - 0.3, y + 0.3, -w, w, GV, bottom=True)
    md.cols.append(col_frustum_rect(3.7, 3.7, 1.0, 1.0, 0.0, 34.0))
    md.cols += [col_box(-0.4, 0.4, y - 0.4, y + 0.4, -w, w) for y, w in ((30.0, 4.2), (25.0, 5.6), (20.0, 4.2))]
    # The wreck: the legs up to the buckle, the rest of the tower lying along +X, bent where it broke.
    W = md.wreck
    stub, upper = Mesh(), Mesh()
    whole = Mesh()
    pylon_tower(whole, GV)
    for pts, uvs, k in whole.faces:
        ys = [p[1] for p in pts]
        (stub if max(ys) <= 9.4 else upper).faces.append((pts, uvs, k))
    W.faces += stub.faces
    put(W, upper, rot(rz=-84, rx=rng.uniform(-8, 8)), (1.5, 0.3, 0.0), pivot=(0.0, 9.0, 0.0))
    A.scorch(W, (-5, 5, -5, 5), s=1.0)
    md.debris += scatter(rng, (-4, 4, -4, 4), [GV, CH], 5, big=1.0)
    F = md.wreck_far
    frustum_rect(F, 3.6, 3.6, 2.8, 2.8, 0.0, 9.0, GV)
    box(F, 4.0, 30.0, 0.0, 3.0, -1.5, 1.5, GV)
    md.wreck_cols += [col_frustum_rect(3.7, 3.7, 2.9, 2.9, 0.0, 9.0), col_box(4.0, 30.0, 0.0, 3.0, -1.6, 1.6)]
    return md


def signal_box():
    """The interlocking tower at the viaduct: 9 by 4.5 m, a brick lever room under a timber operating
    floor with windows on three sides, a slate hip roof with the stove pipe, the outside stair and
    landing, a nameboard, and the rodding run out of its foot."""
    rng = seeded("signal_box")
    md = Model()
    n = md.near
    hx, hz, E1, E2 = 4.5, 2.25, 4.2, 7.9
    box(n, -hx, hx, 0.0, E1, -hz, hz, BRK, top=False)
    box(n, -hx - 0.1, hx + 0.1, E1 - 0.05, E1 + 0.25, -hz - 0.1, hz + 0.1, M["trim_white"], top=False, bottom=True)
    box(n, -hx - 0.2, hx + 0.2, E1 + 0.25, E2, -hz - 0.2, hz + 0.2, M["batten_buff"], top=False)
    for x in np.arange(-3.5, 3.6, 1.4):
        window(n, (x, E1 + 2.3, hz + 0.2), (0, 0, 1), 1.2, 2.0, M["trim_brown"], GL, panes=(2, 3))
        window(n, (x, E1 + 2.3, -hz - 0.2), (0, 0, -1), 1.2, 2.0, M["trim_brown"], GL, panes=(2, 3))
    for s in (-1, 1):
        for z in (-1.0, 1.0):
            window(n, (s * (hx + 0.2), E1 + 2.3, z), (s, 0, 0), 1.2, 2.0, M["trim_brown"], GL, panes=(2, 3))
    for x in (-2.5, 0.0, 2.5):
        window(n, (x, 2.0, hz), (0, 0, 1), 0.9, 1.4, M["trim_white"], GL, panes=(2, 2))
    r0, r1 = hx + 0.75, 1.0
    rz0, rz1 = hz + 0.75, 0.15
    lo = [(-r0, -rz0), (r0, -rz0), (r0, rz0), (-r0, rz0)]
    hi = [(-r1, -rz1), (r1, -rz1), (r1, rz1), (-r1, rz1)]
    for i in range(4):
        j = (i + 1) % 4
        quad(n, (lo[i][0], E2, lo[i][1]), (lo[j][0], E2, lo[j][1]), (hi[j][0], E2 + 2.2, hi[j][1]), (hi[i][0], E2 + 2.2, hi[i][1]), M["slate"],
             ((lo[i][0] + lo[j][0]) / 2, 2.0, (lo[i][1] + lo[j][1]) / 2))
    poly(n, [(x, E2 + 2.2, z) for x, z in hi], M["slate"], UP)
    poly(n, [(x, E2 - 0.01, z) for x, z in lo], M["trim_brown"], -UP)
    cylinder(n, 2.6, -0.8, 0.12, E2 + 0.5, E2 + 3.6, 6, BK_(), top=BK_())
    # The nameboard on the gable side and the stair to the landing at the operating floor's door.
    poly(n, [(-1.4, E2 - 0.9, hz + 0.24), (1.4, E2 - 0.9, hz + 0.24), (1.4, E2 - 0.25, hz + 0.24), (-1.4, E2 - 0.25, hz + 0.24)], M["letters_box"], (0, 0, 1), size=(2.8, 0.65))
    box(n, hx + 0.2, hx + 2.2, E1, E1 + 0.2, -1.6, 1.0, TM, bottom=True)
    for i in range(14):
        y = E1 * (i + 1) / 15
        box(n, hx + 0.9, hx + 2.0, y - 0.05, y, -1.6 - (14 - i) * 0.27, -1.6 - (13 - i) * 0.27, TM, bottom=True)
    beam(n, (hx + 0.9, 0.0, -5.4), (hx + 0.9, E1, -1.6), TM, 0.2)
    beam(n, (hx + 2.0, 0.0, -5.4), (hx + 2.0, E1, -1.6), TM, 0.2)
    railing(n, (hx + 2.2, E1 + 0.2, -1.6), (hx + 2.2, E1 + 0.2, 1.0), 1.0, TM)
    door(n, (hx + 0.2, E1 + 0.25, 0.0), (1, 0, 0), 0.9, 2.1, M["door_green"], M["trim_white"])
    door(n, (-hx, 0.0, 0.0), (-1, 0, 0), 0.9, 2.1, M["door_green"], M["trim_white"])
    # Rodding and wire runs out of the lever room toward the track, on stools.
    for i in range(6):
        z = hz + 0.4 + i * 0.12
        beam(n, (-hx + 0.6 + i * 0.5, 0.25, hz), (-hx + 0.6 + i * 0.5, 0.25, hz + 6.0), ST, 0.05)
    for z in np.arange(hz + 1.0, hz + 6.0, 1.8):
        box(n, -hx + 0.3, -hx + 3.4, 0.0, 0.2, z - 0.1, z + 0.1, TM)
    f = md.far
    box(f, -hx, hx, 0.0, E1, -hz, hz, BRK, top=False)
    box(f, -hx - 0.2, hx + 0.2, E1, E2, -hz - 0.2, hz + 0.2, M["batten_buff"], top=False)
    poly(f, [(-3.9, E1 + 1.3, hz + 0.22), (3.9, E1 + 1.3, hz + 0.22), (3.9, E1 + 3.3, hz + 0.22), (-3.9, E1 + 3.3, hz + 0.22)], GL, (0, 0, 1))
    frustum_rect(f, r0, rz0, r1, rz1, E2, E2 + 2.2, M["slate"], top=M["slate"])
    md.cols += [col_box(-hx - 0.2, hx + 0.2, 0.0, E2 + 2.2, -hz - 0.2, hz + 0.2), col_box(hx + 0.2, hx + 2.2, 0.0, E1 + 1.2, -5.4, 1.0)]
    burnt_frame_box(md, (-hx, hx, -hz, hz), E1, rng)
    return md


def BK_():
    return M["black"]


def burnt_frame_box(md, rect, E1, rng):
    """The signal box's wreck: the brick lever room standing broken, the timber floor above burnt and
    fallen in, the stair down."""
    A.burnt_masonry(md, rect, E1, BRK, M["slate"], rng, far_h=E1 * 0.6)
    W = md.wreck
    x0, x1, z0, z1 = rect
    for i in range(5):
        beam(W, (x0 + 1.0 + i * 1.7, E1 * rng.uniform(0.3, 0.8), z0 + 0.3), (x0 + 0.6 + i * 1.7, 0.4, z1 - 0.3), CH, 0.25)


def tool_house():
    """The section gang's tool house at the portal: a board-and-batten shed 6 by 4 m with a tin roof,
    a stovepipe, a hand car on its setoff and a rack of tools and spare rails by the door."""
    rng = seeded("tool_house")
    md = Model()
    n = md.near
    hx, hz, E, R = 3.0, 2.0, 2.8, 3.9
    box(n, -hx, hx, 0.0, E, -hz, hz, M["batten_grey"], top=False)
    A.ridge_roof(n, -hx, hx, hz, E, R, M["tin"], over=0.35, ends=M["batten_grey"])
    door(n, (0.0, 0.0, hz), (0, 0, 1), 1.8, 2.3, M["batten_grey"], M["trim_brown"])
    window(n, (-hx, 1.6, 0.0), (-1, 0, 0), 0.8, 0.9, M["trim_brown"], GL)
    cylinder(n, 1.8, -0.8, 0.09, R - 0.6, R + 1.0, 6, M["black"], top=M["black"])
    # The hand car on its setoff rails beside the shed.
    for z in (hz + 1.5, hz + 3.0):
        beam(n, (-2.8, 0.15, z - 0.75), (2.8, 0.15, z - 0.75), ST, 0.08)
    box(n, -1.2, 1.2, 0.5, 0.65, hz + 1.4, hz + 3.1, TM, bottom=True)
    for x in (-0.8, 0.8):
        for z in (hz + 1.5, hz + 3.0):
            K.wheel(n, (x, 0.35, z - 0.75), 0.35, 0.1, ST)
    beam(n, (0.0, 0.65, hz + 2.25), (0.0, 1.5, hz + 2.25), ST, 0.08)
    beam(n, (-0.9, 1.5, hz + 2.25), (0.9, 1.5, hz + 2.25), ST, 0.06)
    for i in range(5):
        beam(n, (hx + 0.3, 0.1, -1.6 + i * 0.7), (hx + 0.3, 1.6, -1.4 + i * 0.7), TM if i % 2 else ST, 0.05)
    f = md.far
    box(f, -hx, hx, 0.0, E, -hz, hz, M["batten_grey"], top=False)
    A.ridge_roof(f, -hx, hx, hz, E, R, M["tin"], over=0.0, ends=M["batten_grey"])
    md.cols.append(col_box(-hx, hx, 0.0, R, -hz, hz))
    rect = (-hx, hx, -hz, hz)
    A.burnt_frame(md, rect, E, M["batten_grey"], M["tin"], rng, chimney=(1.8, -0.8, 1.6))
    return md


def vent_house():
    """The tunnel's fan house over the ridge end of the portal: a brick engine house 10 by 7 m under a
    slate roof, its fan casing and the brick stack 16 m tall, whose mouth is its smoke0 point."""
    rng = seeded("vent_house")
    md = Model()
    n = md.near
    hx, hz, E, R = 5.0, 3.5, 5.0, 7.0
    box(n, -hx, hx, 0.0, E, -hz, hz, BRK, top=False)
    A.ridge_roof(n, -hx, hx, hz, E, R, M["slate"], over=0.35, ends=BRK)
    for x in (-2.5, 2.5):
        window(n, (x, 2.8, hz), (0, 0, 1), 1.2, 2.2, M["trim_white"], GL, panes=(2, 3))
    door(n, (-hx, 0.0, 0.0), (-1, 0, 0), 1.4, 2.6, M["oxide"], M["trim_white"])
    # The fan casing: a riveted drum on the house's end with its duct down into the ground.
    A.drum_x(n, hx, hx + 1.6, 3.2, 0.0, 2.8, ST)
    box(n, hx + 0.2, hx + 2.6, 0.0, 1.6, -1.6, 1.6, ST)
    sx, sz, top = -3.2, -5.4, VENT_STACK[1]
    box(n, sx - 1.3, sx + 1.3, 0.0, 2.5, sz - 1.3, sz + 1.3, BRK)
    A.frustum(n, sx, sz, 1.05, 0.75, 2.5, top - 0.8, 12, BRK)
    A.frustum(n, sx, sz, 0.95, 0.95, top - 0.8, top, 12, M["black"], top=M["black"])
    f = md.far
    box(f, -hx, hx, 0.0, E, -hz, hz, BRK, top=False)
    A.ridge_roof(f, -hx, hx, hz, E, R, M["slate"], over=0.0, ends=BRK)
    A.frustum(f, sx, sz, 1.3, 0.95, 0.0, top, 6, BRK, top=M["black"])
    md.cols += [col_box(-hx, hx + 2.6, 0.0, R, -hz, hz), col_cyl(sx, sz, 1.3, 0.0, top)]
    A.burnt_masonry(md, (-hx, hx, -hz, hz), E, BRK, M["slate"], rng, far_h=2.5)
    W = md.wreck
    A.frustum(W, sx, sz, 1.05, 0.95, 2.5, 7.0, 12, BRK, top=CH, tops=[7.0 - rng.uniform(0, 1.6) for _ in range(12)])
    box(W, sx - 1.3, sx + 1.3, 0.0, 2.5, sz - 1.3, sz + 1.3, BRK)
    drum = Mesh()
    A.frustum(drum, 0, 0, 0.95, 0.8, 0.0, top - 8.0, 10, BRK, top=CH)
    put(W, A.lay(drum, rot(rz=-90, ry=30), (sx - 1.0, 0, sz - 2.0), sink=0.3))
    md.wreck_cols += [col_cyl(sx, sz, 1.3, 0.0, 7.0)]
    return md


# The fan house's stack mouth in its frame, written as the file's smoke0 node.
VENT_STACK = (-3.2, 16.0, -5.4)


def tie_stack():
    """The section's stores by the portal: two cribbed stacks of new ties, a rack of spare rails on
    timber blocks and a pile of old ties, the kind a strike sets alight."""
    rng = seeded("tie_stack")
    md = Model()
    n = md.near
    for cx in (-3.2, 3.2):
        for layer in range(7):
            y = layer * 0.2
            if layer % 2 == 0:
                for i in range(9):
                    z = -1.3 + i * 0.32
                    box(n, cx - 1.3, cx + 1.3, y, y + 0.18, z - 0.12, z + 0.12, TI, bottom=layer == 0)
            else:
                for i in range(9):
                    x = cx - 1.2 + i * 0.3
                    box(n, x - 0.12, x + 0.12, y, y + 0.18, -1.3, 1.3, TI)
    for z in (-3.4, -2.4):
        box(n, -6.0, 6.0, 0.0, 0.3, z - 0.15, z + 0.15, TM, bottom=False)
    for j in range(6):
        zc = -3.6 + j * 0.24
        prof = [(zc - 0.07, 0.3), (zc + 0.07, 0.3), (zc + 0.035, 0.45), (zc - 0.035, 0.45)]
        p = Mesh()
        prism(p, [(-z, y) for z, y in prof], -5.5, 5.5, ST, ST, ends=(True, True), bottom=True)
        put(n, p, rot(ry=90))
    for i in range(10):
        R = rot(rng.uniform(-8, 8), rng.uniform(0, 180), rng.uniform(-10, 10))
        n.faces += A.lay(K.plank(TI, 2.6, 0.24, 0.18, np.eye(3), (0, 0, 0)), R, (rng.uniform(-6, -3), 0, rng.uniform(2.2, 4.2)), sink=-0.18 * (i % 3)).faces
    f = md.far
    for cx in (-3.2, 3.2):
        box(f, cx - 1.3, cx + 1.3, 0.0, 1.4, -1.4, 1.4, TI)
    box(f, -6.0, 6.0, 0.0, 0.45, -3.7, -2.2, ST)
    md.cols += [col_box(-4.5, 4.5, 0.0, 1.4, -1.4, 1.4), col_box(-6.0, 6.0, 0.0, 0.45, -3.7, -2.2)]
    rect = (-6.0, 6.0, -4.0, 4.5)
    W = md.wreck
    A.scorch(W, rect, s=1.15)
    for cx in (-3.2, 3.2):
        A.heap(W, CH, cx, 0.0, 2.0, 0.9, rng)
        for i in range(6):
            R = rot(rng.uniform(-14, 14), rng.uniform(0, 180), rng.uniform(-20, 20))
            W.faces += A.lay(K.plank(TI if i % 3 == 0 else CH, 2.6, 0.24, 0.18, np.eye(3), (0, 0, 0)), R, (cx + rng.uniform(-1.5, 1.5), 0, rng.uniform(-1.5, 1.5)), sink=0.05).faces
    for j in range(6):
        p = Mesh()
        box(p, -5.5, 5.5, 0.0, 0.15, -0.07, 0.07, ST)
        put(W, p, rot(ry=rng.uniform(-6, 6), rz=rng.uniform(-3, 3)), (rng.uniform(-0.5, 0.5), 0.05, -3.6 + j * 0.3))
    md.debris += scatter(rng, rect, [TI, CH], 6)
    F = md.wreck_far
    A.scorch(F, rect, n=8)
    box(F, -4.5, 4.5, 0.0, 0.7, -1.4, 1.4, CH)
    md.wreck_cols.append(col_box(-4.5, 4.5, 0.0, 0.8, -1.5, 1.5))
    return md


# ---- the road trestle, laid bay by bay (SetPieceKit.Trestle)

# A bay's length, its deck over the bed and what a ramp falls along it (SetPieceKit holds the same), half its deck.
TRESTLE, TRESTLE_DECK, TRESTLE_DROP, TRESTLE_HALF = 18.0, 5.6, 1.5, 3.3
BENTS = (-6.0, 0.0, 6.0)


def trestle_piles(x):
    """A bent's five piles at x as (foot, head) pairs, the outer two battered."""
    head = TRESTLE_DECK - 0.85
    return [((x, -1.5, z * (1.0 + (0.3 if abs(z) > 2.0 else 0.0))), (x, head, z)) for z in (-2.7, -1.35, 0.0, 1.35, 2.7)]


def trestle(drop):
    """One bay of a county road's timber trestle: a plank deck 6.6 m wide on five stringers, wheel boards along it,
    white rails, and three pile bents 6 m apart with sway braces. A ramp is the same bay sheared down along +X, so
    its piles stay upright. The wreck: the deck fallen in between burnt piles, a gap a bay long."""
    def build():
        rng = seeded("trestle_%g" % drop)
        md = Model()
        n = md.near
        L, F, W = TRESTLE / 2, TRESTLE_DECK, TRESTLE_HALF
        WH, DK = M["trim_white"], M["deck"]
        for i in range(30):
            x0, y = -L + i * 0.6, F + rng.uniform(-0.03, 0.0)
            box(n, x0 + 0.015, x0 + 0.585, y - 0.1, y, -W - rng.uniform(0.0, 0.08), W + rng.uniform(0.0, 0.08), TI if rng.uniform() < 0.12 else DK, bottom=True)
        for s in (-1, 1):
            for x0 in (-L, -L + 6.0, -L + 12.0):
                box(n, x0 + 0.02, x0 + 5.98, F, F + 0.05, s * 0.95 - 0.38, s * 0.95 + 0.38, TI)
        for z in (-2.7, -1.35, 0.0, 1.35, 2.7):
            box(n, -L, L, F - 0.5, F - 0.1, z - 0.13, z + 0.13, TI, top=False, bottom=True)
        for x in BENTS:
            box(n, x - 0.18, x + 0.18, F - 0.85, F - 0.5, -3.35, 3.35, TI, bottom=True)
            for foot, head in trestle_piles(x):
                beam(n, foot, head, TI, 0.3)
            for s in (-1, 1):
                beam(n, (x + s * 0.2, 0.7, -s * 3.2), (x + s * 0.2, F - 1.0, s * 2.6), TI, 0.16)
        for s in (-1, 1):
            beam(n, (-L, 2.0, s * 3.25), (L, 2.0, s * 3.25), TI, 0.18)
            beam(n, (BENTS[0], 2.0, s * 3.25), (BENTS[1], F - 0.7, s * 2.95), TI, 0.16)
            beam(n, (BENTS[2], 2.0, s * 3.25), (BENTS[1], F - 0.7, s * 2.95), TI, 0.16)
            # The kerb, and the rail's posts and boards.
            box(n, -L, L, F, F + 0.2, *sorted((s * 3.0, s * 3.2)), DK)
            for j in range(8):
                x = -L + 1.125 + j * 2.25
                box(n, x - 0.07, x + 0.07, F - 0.45, F + 1.1, *sorted((s * 3.3, s * 3.44)), WH)
            for y in (F + 0.55, F + 0.95):
                box(n, -L, L, y, y + 0.16, *sorted((s * 3.24, s * 3.3)), WH, bottom=True)
        f = md.far
        box(f, -L, L, F - 0.5, F, -W, W, DK, bottom=True)
        for s in (-1, 1):
            box(f, -L, L, F + 0.5, F + 1.1, *sorted((s * 3.24, s * 3.34)), WH, bottom=True)
        for x in BENTS:
            for foot, head in trestle_piles(x):
                beam(f, foot, (head[0], F - 0.5, head[2]), TI, 0.3)
        md.cols.append(col_box(-L, L, F - 0.5, F + 0.05, -W - 0.1, W + 0.1))
        md.cols += [col_box(-L, L, F, F + 1.1, *sorted((s * 3.2, s * 3.45))) for s in (-1, 1)]
        md.cols += [col_box(x - 0.3, x + 0.3, -1.5, F - 0.5, -3.4, 3.4) for x in BENTS]

        w = md.wreck
        for x in BENTS:
            for foot, head in trestle_piles(x):
                a, b = V(foot), V(head)
                top = a + (b - a) * rng.uniform(0.42, 1.0)
                joint = a + (top - a) * rng.uniform(0.55, 0.8)
                beam(w, a, joint, TI, 0.3)
                beam(w, joint, top, CH, 0.28)
                beam(md.wreck_far, a, top, CH, 0.3)
        # The deck: a length hung from the next bay at either end, its foot on the bed, and one lying across the middle.
        for x, length, lean, roll in ((-L, 6.6, -44.0, 4.0), (L, 5.4, 52.0, -7.0), (-0.6, 5.2, 14.0, 24.0)):
            hung = Mesh()
            for i in range(int(length / 0.6)):
                if rng.uniform() < 0.82:
                    box(hung, i * 0.6 + 0.02, i * 0.6 + 0.57, -0.1, 0.0, -W * rng.uniform(0.7, 1.0), W * rng.uniform(0.7, 1.0), CH if rng.uniform() < 0.55 else DK, bottom=True)
            for z in (-2.7, 0.0, 2.7):
                box(hung, 0.0, length * rng.uniform(0.85, 1.05), -0.5, -0.1, z - 0.13, z + 0.13, CH, bottom=True)
            turn, at = rot(rx=roll, rz=lean), (x, F - 0.05, 0.0)
            if x > 0:
                turn, at = rot(ry=180) @ rot(rx=roll, rz=-lean), at
            elif x > -1.0:
                at = (x - length / 2, 1.5, 0.3)
            put(w, hung, turn, at)
            put(md.wreck_far, col_box(0.0, length, -0.5, 0.0, -W * 0.8, W * 0.8), turn, at)
            md.wreck_cols.append(moved(col_box(0.0, length, -0.5, 0.0, -W, W), turn, at))
        md.wreck_far.faces = [(p, u, CH) for p, u, _ in md.wreck_far.faces]
        md.wreck_cols += [col_box(x - 0.3, x + 0.3, -1.5, 2.4, -3.4, 3.4) for x in BENTS]
        for i in range(8):
            md.debris.append(K.plank(CH if i % 2 else DK, rng.uniform(2.2, 4.8), 0.45, 0.12, rot(rng.uniform(-20, 20), rng.uniform(0, 180), rng.uniform(-15, 15)),
                                     (rng.uniform(-7, 7), F - 0.4, rng.uniform(-2.5, 2.5))))
        for m in [n, f, w, md.wreck_far] + md.cols + md.debris + md.wreck_cols:
            m.faces = [([V((p[0], p[1] - drop * (p[0] + L) / TRESTLE, p[2])) for p in pts], uvs, k) for pts, uvs, k in m.faces]
        return md
    return build


# ---- the towns' street lamps. Each lantern's glass is GeneratedModels' Spec.Lamp point; keep them in step.

STREET_LAMP_H = 4.6
POLE_LAMP_H, POLE_ARM = 7.0, 1.3


def toppled(md, post, foot, h, k):
    """A lamp's wreck: post's faces above foot lying along +X from the stump, which stands to foot; h is its height."""
    stub, upper = Mesh(), Mesh()
    for pts, uvs, kk in post.faces:
        (stub if max(p[1] for p in pts) <= foot + 0.01 else upper).faces.append((pts, uvs, kk))
    md.wreck.faces += stub.faces
    put(md.wreck, upper, rot(rz=-88), (0.3, 0.12 - foot, 0.0), pivot=(0.0, foot, 0.0))
    md.wreck_far.faces += stub.faces
    box(md.wreck_far, 0.3, 0.3 + h - foot, 0.0, 0.3, -0.15, 0.15, k)
    md.wreck_cols += [col_cyl(0.0, 0.0, 0.25, 0.0, foot)]


def street_lamp():
    """A town's main-street lamp: the dam's cast-iron post (lamp_post) 4.6 m tall, its lantern glazed. Its wreck is
    the post snapped at its base, lying."""
    md = Model()
    lamp_post(md.near, (0.0, 0.0, 0.0), STREET_LAMP_H, M["black"], GL)
    box(md.far, -0.12, 0.12, 0.0, STREET_LAMP_H, -0.12, 0.12, M["black"])
    md.cols.append(col_cyl(0.0, 0.0, 0.25, 0.0, STREET_LAMP_H))
    toppled(md, md.near, 0.8, STREET_LAMP_H, M["black"])
    return md


def pole_lamp():
    """A company town's lamp: a timber pole 7 m tall, a steel arm 1.3 m out toward the street (+Z) and an enamelled
    shade over a bare bulb. Its wreck is the pole snapped at a metre, lying."""
    md = Model()
    n = md.near
    h, a = POLE_LAMP_H, POLE_ARM
    # In two lengths, so the wreck snaps it at the joint.
    cylinder(n, 0.0, 0.0, 0.13, 0.0, 1.0, 8, TM)
    cylinder(n, 0.0, 0.0, 0.13, 1.0, h, 8, TM, top=TM)
    beam(n, (0.0, h - 0.5, 0.0), (0.0, h - 0.5, a), ST, 0.06)
    beam(n, (0.0, h - 1.3, 0.0), (0.0, h - 0.5, a * 0.7), ST, 0.04)
    A.frustum(n, 0.0, a, 0.08, 0.34, h - 0.85, h - 0.55, 10, GV, top=GV)
    cylinder(n, 0.0, a, 0.07, h - 0.95, h - 0.85, 6, M["lamp"], top=M["lamp"], bottom=M["lamp"])
    f = md.far
    box(f, -0.13, 0.13, 0.0, h, -0.13, 0.13, TM)
    box(f, -0.2, 0.2, h - 0.85, h - 0.5, -0.1, a + 0.3, GV)
    md.cols.append(col_cyl(0.0, 0.0, 0.2, 0.0, h))
    toppled(md, n, 1.0, h, TM)
    return md


# ---- the table: (file, builder, label, kit atlas stem or None, near atlas, wreck atlas or 0)

LANDMARKS = (
    [("viaduct_bay", viaduct_bay, "Viaduct bay, 45 m", "viaduct")]
    + [("viaduct_pier_%d" % h, viaduct_pier(h), "Pier, %d m" % h, "viaduct") for h in PIER_HEIGHTS]
    + [("viaduct_starling", viaduct_starling, "Starling (cutwater)", "viaduct"),
       ("viaduct_abutment", viaduct_abutment, "Abutment and wing walls", "viaduct")]
    + [("tunnel_portal" + s, tunnel_portal(s), "Portal" + (" (fighter bore)" if s else " (Balmoral bore)"), "tunnel") for s in BORES]
    + [("tunnel_lining" + s, tunnel_lining(s), "Lining, 24 m" + (" (fighter bore)" if s else " (Balmoral bore)"), "tunnel") for s in BORES]
    + [("tunnel_lining_mouth" + s, tunnel_lining(s, mouth=True), "Mouth lining, 48 m" + (" (fighter bore)" if s else " (Balmoral bore)"), "tunnel")
       for s in BORES]
    + [("dam_block_%d" % h, dam_block(h), "Dam block, %d m" % h, "dam") for h in BLOCK_HEIGHTS]
    + [("dam_spillway_%d" % h, dam_spillway(h), "Spillway bay, %d m" % h, "dam") for h in SPILL_HEIGHTS]
    + [("dam_abutment", dam_abutment, "Dam abutment and pylons", "dam"),
       ("dam_intake", dam_intake, "Intake tower and footbridge", "dam")]
)

WORKS = [
    ("hydro_powerhouse", hydro_powerhouse, "Hydro powerhouse, penstocks, tailrace", 1024, 512),
    ("transformer_yard", transformer_yard, "Transformer yard", 512, 512),
    ("pylon", pylon, "Transmission pylon", 512, 256),
    ("signal_box", signal_box, "Signal box", 512, 256),
    ("tool_house", tool_house, "Tool house and hand car", 512, 256),
    ("vent_house", vent_house, "Fan house and stack", 512, 256),
    ("tie_stack", tie_stack, "Tie and rail stacks", 512, 256),
    ("street_lamp", street_lamp, "Street lamp", 256, 128),
    ("pole_lamp", pole_lamp, "Company town pole lamp", 256, 128),
    ("trestle_bay", trestle(0.0), "Road trestle bay, 18 m", 1024, 512),
    ("trestle_ramp", trestle(TRESTLE_DROP), "Road trestle ramp, 18 m", 1024, 512),
]

# The works whose windows light at dusk and night; none of this module's.
LIT = ()
KIT_ATLAS = {"viaduct": 2048, "tunnel": 2048, "dam": 2048}


def look(albedo, ao, grime, relief):
    """The baked colour: occlusion, the photo's relief, and grime (the ground band and the rain
    streaks down a face) darkening toward damp grey-green."""
    shade = 0.36 + 0.64 * ao
    lift = np.clip(1.0 + 0.9 * relief, 0.65, 1.35)
    g = 0.5 * np.clip(grime, 0.0, 1.0)
    col = albedo * (shade * lift)[:, :, None]
    return col * (1 - g[:, :, None]) + np.array((0.030, 0.034, 0.028)) * g[:, :, None]


def foam(size=512, seed=7):
    """White water: streaks along v (the flow) broken by noise, linear light, row 0 at the bottom."""
    rng = np.random.default_rng(seed)
    base = rng.random((size // 8, size // 32))
    base = np.kron(base, np.ones((8, 32)))
    fine = rng.random((size, size // 4))
    fine = np.kron(fine, np.ones((1, 4)))
    v = 0.55 * base + 0.45 * fine
    v = np.clip((v - 0.25) / 0.6, 0, 1) ** 0.7
    # Dark streaks where the sheet thins over the concrete.
    v = np.where(base < 0.12, 0.25 * v, v)
    col = np.stack([0.40 + 0.55 * v, 0.44 + 0.53 * v, 0.46 + 0.51 * v], axis=2)
    return col


def pool(size=128):
    """A lamp's warm pool on dark brick: bright at the middle, gone by the edge, linear light."""
    r = np.hypot(*np.meshgrid(np.linspace(-1, 1, size), np.linspace(-1, 1, size)))
    v = np.clip(1.0 - r, 0.0, 1.0) ** 2
    return np.stack([0.004 + 0.62 * v, 0.0035 + 0.42 * v, 0.003 + 0.20 * v], axis=2)


def photos(folder):
    """Each material's colour (linear) and normal, as coal_town.photos, with dark-inked lettering
    and the generated white water."""
    import model_bake as B
    out, by = [], {}
    for stem, asset, tile, tint, paint, cover in MATS:
        if isinstance(asset, tuple):
            under = by[asset[0]]
            ink = asset[2] if len(asset) > 2 else (0.62, 0.60, 0.54)
            colour = A.lettering(under.colour, asset[1], cell=12, ink=ink)
            normal = None if under.normal is None else under.normal[:colour.shape[0], :colour.shape[1]]
            out.append(B.Photo(stem, colour, normal, tile))
        elif asset is None:
            out.append(B.Photo(stem, np.ones((8, 8, 3)) * np.array(tint), None, tile))
        elif asset == "GEN:foam":
            out.append(B.Photo(stem, foam() * np.array(tint), None, tile))
        elif asset == "GEN:pool":
            out.append(B.Photo(stem, pool(), None, tile))
        else:
            base = os.path.join(folder, asset)
            colour = B.repaint(B.load_photo(os.path.join(base, "diff_1k.jpg")), tint, paint, cover)
            normal = B.load_photo(os.path.join(base, "nor_gl_1k.jpg"))
            out.append(B.Photo(stem, colour, normal, tile))
        by[stem] = out[-1]
    return out


def streaks(mat):
    """Adds rain streaks to a bake material's grime: a noise stretched down the face (Blender's Z),
    so stains run under copings, spouts and string courses."""
    nt = mat.node_tree
    geo = next(n for n in nt.nodes if n.type == "NEW_GEOMETRY")
    mul = next(n for n in nt.nodes if n.type == "MATH" and n.operation == "MULTIPLY")
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    scale = nt.nodes.new("ShaderNodeVectorMath")
    scale.operation = "MULTIPLY"
    scale.inputs[1].default_value = (0.9, 0.9, 0.035)
    nt.links.new(geo.outputs["Position"], scale.inputs[0])
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 1.0
    noise.inputs["Detail"].default_value = 4.0
    nt.links.new(scale.outputs["Vector"], noise.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeMapRange")
    ramp.inputs["From Min"].default_value = 0.52
    ramp.inputs["From Max"].default_value = 0.72
    ramp.inputs["To Max"].default_value = 0.75
    nt.links.new(noise.outputs["Fac"], ramp.inputs["Value"])
    mx = nt.nodes.new("ShaderNodeMath")
    mx.operation = "MAXIMUM"
    nt.links.new(mul.outputs["Value"], mx.inputs[0])
    nt.links.new(ramp.outputs["Result"], mx.inputs[1])
    nt.links.new(mx.outputs["Value"], bsdf.inputs["Emission Color"])


STAINED = ("ashlar", "dressed", "formed", "concrete", "brick", "whitewash") + tuple(k + str(i) for k in ("brick_l", "smoke_l", "crown_l") for i in range(len(LIGHT_LEVELS)))


def to_objects(md, mats, col_mat, wreck):
    objs = K.objects(md, mats, col_mat, wreck=wreck)
    if getattr(md, "unlit", None) is not None and md.unlit.faces:
        objs.append(cb.to_object("unlit0", md.unlit, 0, mats))
    return objs


def grounded(objs):
    """Moves objs so their lowest point is at Blender's Z = 0 for the bake (its grime band and ground
    plane), returning the offset to undo."""
    lo = min(min((o.matrix_world @ __import__("mathutils").Vector(c)).z for c in o.bound_box) for o in objs)
    for o in objs:
        o.location.z -= lo
    return lo


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.join(HERE, "models"))
    p.add_argument("--only", nargs="*", help="kits (viaduct, tunnel, dam) or works to write")
    p.add_argument("--render", help="folder for the contact-sheet cells (a setpieces/ folder is made in it)")
    p.add_argument("--data-root", default=os.environ.get("CSVM_DATA_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(HERE))))
    p.add_argument("--photos", help="the Poly Haven downloads (MATERIALS.md); default <data-root>/build-inputs/polyhaven, fetched by scripts/FetchPhotos.ps1")
    p.add_argument("--chapter")
    p.add_argument("--panes", action="store_true", help="write only the lit works' <model>.panes.json, with no bake")
    return p.parse_args(argv)


def report(name, md, objs, path):
    unlit = getattr(md, "unlit", None)
    print("SETPIECES %s: near0 %d, far %d, unlit %d, collision %d hull(s)%s; %s (%d bytes)" % (
        name, md.near.triangles(), md.far.triangles(), 0 if unlit is None else unlit.triangles(), len(md.cols),
        "" if not md.wreck.faces else "; wreck_near0 %d, wreck_far %d, debris %d piece(s) %d, wreck_collision %d" % (
            md.wreck.triangles(), md.wreck_far.triangles(), len(md.debris), sum(d.triangles() for d in md.debris), len(md.wreck_cols)),
        path, os.path.getsize(path)))


def main():
    import model_bake as B
    args = parse_args()
    if args.panes:
        for name, build, *_ in WORKS:
            if name in LIT and (not args.only or name in args.only):
                lit, near = Mesh(), build().near
                # A strip of roof glazing is no window: as one it would burn as a single long lamp.
                lit.faces = [f for f in near.faces if np.ptp([V(p) for p in f[0]], axis=0).max() < 6.0]
                print("SETPIECES %s: %d window(s)" % (name, K.write_panes(os.path.join(args.out, name + ".panes.json"), lit, {M["glass"]: [(0, 0, 1, 1)]})))
        return
    folder = args.photos or os.path.join(args.data_root, "build-inputs", "polyhaven")
    if not os.path.isdir(folder):
        raise SystemExit("no Poly Haven downloads at %s (scripts/FetchPhotos.ps1 fetches them)" % folder)
    vb.reset_scene()
    os.makedirs(args.out, exist_ok=True)
    mats = [B.material(p) for p in photos(folder)]
    for (stem, *_), mat in zip(MATS, mats):
        if stem in STAINED:
            streaks(mat)
    col_mat = bpy.data.materials.new("collision")
    B.setup(ao_distance=4.0)
    built = {}
    want = set(args.only or [])
    # Each landmark kit: every piece's near, far and unlit meshes in one atlas, then each file.
    for kit, size in KIT_ATLAS.items():
        rows = [r for r in LANDMARKS if r[3] == kit]
        if want and kit not in want and not any(r[0] in want for r in rows):
            continue
        pieces = []
        for name, build, label, _ in rows:
            md = build()
            # A viaduct piece's far is its near, baked alone at a lower density, so the two LODs bake the same
            # occlusion and grime and a deck that crosses the LOD distance reads as one stone.
            if kit == "viaduct":
                md.far = K.moved(md.near)
            objs = to_objects(md, mats, col_mat, wreck=False)
            role = {o: o.name.split(".")[0] for o in objs}
            for o in objs:
                if "collision" not in role[o]:
                    B.flip_uv0(o)
            pieces.append((name, md, objs, role))
        groups, shrink, moves = [], [], []
        for name, md, objs, role in pieces:
            drawn = [o for o in objs if role[o] in ("near0", "unlit0")]
            far = [o for o in objs if role[o] == "far"]
            moves.append((objs, grounded(objs)))
            groups += [drawn, far]
            shrink += far
        everything = list(bpy.context.scene.objects)
        B.bake(kit, groups, size, args.out, everything, look, shrink=shrink)
        for objs, lo in moves:
            for o in objs:
                o.location.z += lo
        # A kit's pieces stand in the scene together, so Blender suffixed their names (near0.001): each takes
        # its bare node names only while it is exported.
        for name, md, objs, role in pieces:
            for o in objs:
                o.name = name + "|" + role[o]
        for name, md, objs, role in pieces:
            # Each lamp's glass as an empty, lamp0, lamp1 ..., for SetPieceKit.LampsOf to stand a light at.
            for i, (x, y, z) in enumerate(getattr(md, "lamps", None) or []):
                mark = bpy.data.objects.new("lamp%d" % i, None)
                mark.location = (x, -z, y)
                bpy.context.scene.collection.objects.link(mark)
                objs.append(mark)
                role[mark] = "lamp%d" % i
            for o in objs:
                o.name = role[o]
            path = cb.export(objs, args.out, "", name, image_format="NONE")
            report(name, md, objs, path)
            for o in objs:
                o.name = name + "|" + role[o]
            built[name] = objs
    for name, build, label, near_size, wreck_size in WORKS:
        if want and name not in want:
            continue
        md = build()
        objs = to_objects(md, mats, col_mat, wreck=True)
        role = {o: o.name.split(".")[0] for o in objs}
        for o in objs:
            if "collision" not in role[o]:
                B.flip_uv0(o)
        pick = {r: [o for o in objs if role[o] == r or (r == "debris" and role[o].startswith("debris"))]
                for r in ("near0", "far", "wreck_near0", "wreck_far", "debris")}
        everything = list(bpy.context.scene.objects)
        B.bake(name, [pick["near0"], pick["far"]], near_size, args.out, everything, look, shrink=pick["far"])
        B.bake(name + "_wreck", [pick["wreck_near0"] + pick["debris"], pick["wreck_far"]], wreck_size,
               args.out, everything, look, normal=False, shrink=pick["wreck_far"])
        if name == "vent_house":
            mark = bpy.data.objects.new("smoke0", None)
            mark.location = (VENT_STACK[0], -VENT_STACK[2], VENT_STACK[1])
            bpy.context.scene.collection.objects.link(mark)
            objs.append(mark)
            role[mark] = "smoke0"
        if name == "pylon":
            for i, (x, y, z) in enumerate(PYLON_WIRES):
                mark = bpy.data.objects.new("wire%d" % i, None)
                mark.location = (x, -z, y)
                bpy.context.scene.collection.objects.link(mark)
                objs.append(mark)
                role[mark] = "wire%d" % i
        path = cb.export(objs, args.out, "", name, image_format="NONE")
        report(name, md, objs, path)
        for o in objs:
            o.name = name + "|" + role[o]
        built[name] = objs
    if args.render:
        import setpieces_render
        setpieces_render.render_all(built, os.path.join(args.render, "setpieces"))


if __name__ == "__main__":
    main()
