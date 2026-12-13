"""The career's cargo airship (#589): a rigid cargo hull of our own, on farms.py's blocks and photo bake.

One file, models/cargo_hull.glb.bin, in the gamez frame: metres, Y up, the bow toward -Z, starboard +X, the
origin at the envelope's middle. The hull is the size and outline class of C2's cargozep2: 666 long, 104 beam,
98 tall. Its nodes, each drawn in the model's frame:

- fins: the four tail fins, painted with the envelope.
- near0: the parts that never change: keel gallery, cargo hold, control car, struts, turret seats.
- envelope0..4: the five canvas sections, bow first, split at z = -194, -64, 64, 194. One gas bag each.
- frame0..4: the rib frame under each section, which is what a burnt section leaves.
- leng1..4 and reng1..4: the nacelles, port and starboard, bow first, each with <name>_prop (the propeller,
  which turns about Z through the empty <name>_hub) and <name>_wreck (the burnt nacelle that replaces both).
- turret0..3 and gun0..3: each turret's traversing cupola and its elevating guns, barrels along -Z, with the
  burnt cupola turret0_wreck a dead one leaves and the
  empties turret0_at (traverse pivot), gun0_at (trunnions) and firepoint0. 0 and 1 are dorsal, 2 and 3 ventral.
- crane_side, crane_trapeze, crane_stern, deck: the four fittings, with the empties hookpoint_side,
  hookpoint_trapeze, hookpoint_stern and deckpoint. A hull shows one crane, and the deck or not.
- fins_flat, fins_steep, fins_long, fins_swept, fins_arc: five more cross tails a hull may wear in place of fins.
- fins_h: the H tail a decked hull wears in place of fins, with its own logo_finh_r and logo_finh_l.
- logo_r, logo_l, logo_fin_r, logo_fin_l: the owner's logo on each flank and each face of the upper fin, their
  UV 0..1 across the square, material logo.
- mid and far: the whole hull as stand-ins; mid_deck the deck's.
- collision0..n: convex hulls of the body. col_<part>: a nacelle's, a turret's or a fitting's own hull.
- debris0..n: loose girders and canvas the falling hull sheds.

Two atlases: cargo_hull (envelope, frame, near0, stand-ins) and cargo_hull_fit (nacelles, turrets, fittings,
debris), each with its _n normal map. The hull is painted at run time: cargo_hull_mask_<layout>.jpg.bin holds,
on the cargo_hull atlas's UV, how much of each texel takes the owner's colour 1 (red), 2 (green) and 3 (blue);
black is bare canvas or structure. LAYOUTS has the four layouts, one per kind of owner.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species cargo_hull -NoRender.
"""

import argparse
import json
import math
import os
import sys
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "model_kit"))
sys.path.insert(0, HERE)
import coal_town as A  # noqa: E402
import farms as F  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import V, Mesh, beam, box, moved, poly, put, rot  # noqa: E402

cb = K.cb
bpy = cb.bpy
vb = cb.vb
UP = np.array((0.0, 1.0, 0.0))
NAME = "cargo_hull"

# Tiles are a ship's, not a shed's: a photo spans about as many metres as its 1K holds atlas texels, so the bake
# reads it as weathering instead of sampling noise.
MATS = F.MATS + [
    ("hull_canvas", "dirty_concrete", 90.0, (1.0, 1.0, 1.0), (0.66, 0.64, 0.58), 0.9),
    ("hull_tape", "dirty_concrete", 90.0, (1.0, 1.0, 1.0), (0.45, 0.44, 0.40), 0.9),
    ("hull_plate", "rusty_metal_sheet", 60.0, (1.0, 1.0, 1.0), (0.55, 0.57, 0.59), 0.82),
    ("hull_steel", "rusty_metal_sheet", 60.0, (1.0, 1.0, 1.0), (0.21, 0.22, 0.24), 0.85),
    ("hull_girder", "rusty_metal_02", 40.0, (1.0, 1.0, 1.0), (0.44, 0.45, 0.46), 0.7),
    ("hull_dark", None, 1.0, (0.03, 0.03, 0.035), None, 0.0),
    ("hull_glass", None, 1.0, (0.05, 0.08, 0.10), None, 0.0),
    ("hull_deck", "weathered_planks", 16.0, (0.95, 0.88, 0.76), None, 0.0),
    ("hull_white", None, 1.0, (0.78, 0.78, 0.74), None, 0.0),
    ("hull_cable", None, 1.0, (0.07, 0.07, 0.07), None, 0.0),
    ("fit_steel", "rusty_metal_sheet", 20.0, (1.0, 1.0, 1.0), (0.23, 0.24, 0.26), 0.85),
    ("fit_plate", "rusty_metal_sheet", 20.0, (1.0, 1.0, 1.0), (0.52, 0.54, 0.56), 0.82),
    ("fit_girder", "rusty_metal_02", 14.0, (1.0, 1.0, 1.0), (0.40, 0.41, 0.42), 0.7),
    ("hull_bag", "dirty_concrete", 60.0, (1.0, 1.0, 1.0), (0.62, 0.55, 0.40), 0.85),
]
CALM = {"hull_canvas": 0.6, "hull_tape": 0.6, "hull_bag": 0.7}
M = {name: i for i, (name, *_) in enumerate(MATS)}
CH = M["char"]
K.configure([t for _, _, t, *_ in MATS], CH)
CV, TP, PL, ST, GI, DK, GL = (M[k] for k in ("hull_canvas", "hull_tape", "hull_plate", "hull_steel", "hull_girder", "hull_dark", "hull_glass"))
DE, WH, CA, FS, FP, FG = (M[k] for k in ("hull_deck", "hull_white", "hull_cable", "fit_steel", "fit_plate", "fit_girder"))
BAG = M["hull_bag"]

# ---- the envelope: half-length, half-beam, half-height, stringers, and the five sections' ends

L, RX, RY, SIDES = 333.0, 52.0, 49.0, 36
SECT = [-333.0, -194.0, -64.0, 64.0, 194.0, 333.0]
RINGS = 12


def prof(z):
    """The envelope's radius at z as a share of its greatest: an elliptic bow, a parallel middle, a tapered stern."""
    t = (z + L) / (2 * L)
    if t < 0.18:
        return math.sqrt(max(0.0, 1 - ((0.18 - t) / 0.18) ** 2))
    if t < 0.55:
        return 1.0
    return 1 - 0.93 * ((t - 0.55) / 0.45) ** 1.8


def hull(th, z, s=1.0, off=0.0):
    k = prof(z) * s
    return V(((RX * k + off) * math.cos(th), (RY * k + off) * math.sin(th), z))


def under(x, z):
    """The envelope's underside over (x, z)."""
    k = prof(z)
    return -RY * k * math.sqrt(max(0.0, 1 - (x / (RX * k)) ** 2))


def ring(z, n=SIDES, sag=True, s=1.0):
    """A ring's points: each stringer and, with sag, the point halfway to the next, all on the hull's ellipse."""
    pts, half = [], math.pi / n
    for i in range(n):
        th = 2 * math.pi * i / n + half
        pts.append(hull(th, z, s))
        if sag:
            pts.append(hull(th + half, z, s))
    return pts


def skin(m, a, b, k, flip=False):
    """The band between two rings. Its UV runs round the hull and along it in metres over the material's tile, so
    the photo crosses the facets unbroken; a planar map a facet would turn the envelope into a patchwork."""
    n = len(a)
    for i in range(n):
        j = (i + 1) % n
        q = [a[i], a[j], b[j], b[i]]
        mid = sum(q) / 4
        out = V((mid[0], mid[1], 0.0))
        th0 = math.atan2(mid[1] / RY, mid[0] / RX)
        uvs = []
        for p in q:
            th = math.atan2(p[1] / RY, p[0] / RX) if abs(p[0]) + abs(p[1]) > 1e-6 else th0
            th = th0 + math.atan2(math.sin(th - th0), math.cos(th - th0))
            uvs.append((th * 50.0 / K.TILE[k], p[2] / K.TILE[k]))
        m.face(q, uvs, k, -out if flip else out)


def section_z(si):
    return [float(z) for z in np.linspace(SECT[si], SECT[si + 1], RINGS + 1)]


def envelope(si):
    m = Mesh()
    zs = section_z(si)
    for za, zb in zip(zs, zs[1:]):
        skin(m, ring(za), ring(zb), CV)
    if si == 4:
        tip = V((0.0, 0.0, L + 5.0))
        r = ring(L)
        for i in range(len(r)):
            a, b = r[i], r[(i + 1) % len(r)]
            poly(m, [a, b, tip], CV, V((a[0] + b[0], a[1] + b[1], 4.0)))
    # The gas bag's domed ends, so a burnt neighbour shows a closed bag and not the inside of a tube.
    for z, d in ((zs[0], 1), (zs[-1], -1)):
        if abs(z) < L:
            r, top = ring(z + d * 1.5, sag=0, s=0.955), V((0.0, 0.0, z - d * 9.0))
            for i in range(len(r)):
                poly(m, [r[i], r[(i + 1) % len(r)], top], BAG, (0, 0, -d))
            # The collar from the canvas's edge in to the dome, so no sky shows between the two.
            o = ring(z)
            for i in range(len(r)):
                j = (i + 1) % len(r)
                poly(m, [o[2 * i], o[2 * i + 1], o[(2 * i + 2) % len(o)], r[j], r[i]], BAG, (0, 0, -d))
    # A doped tape over every other ring, where the canvas is laced to a main frame.
    for z in zs[0::2]:
        if prof(z) > 0.12 and (si == 0 or z > zs[0]):
            skin(m, ring(z - 0.6, s=1.003), ring(z + 0.6, s=1.003), TP)
    return m


def frame(si):
    """The section's ribs: a ring girder at each main frame and twelve longitudinals between them."""
    m = Mesh()
    zs = section_z(si)
    main = [z for z in zs[0::2] if prof(z) > 0.1]
    for z in main:
        o, i_ = ring(z, sag=0, s=0.985), ring(z, sag=0, s=0.93)
        for k in range(SIDES):
            j = (k + 1) % SIDES
            for s in (-1, 1):
                poly(m, [o[k], o[j], i_[j], i_[k]], GI, (0, 0, s))
        fa, fb = ring(z - 0.7, sag=0, s=0.93), ring(z + 0.7, sag=0, s=0.93)
        skin(m, fa, fb, GI)
        skin(m, fa, fb, GI, flip=True)
    for g in range(12):
        th = 2 * math.pi * g / 12 + math.pi / SIDES
        for za, zb in zip(zs, zs[1:]):
            if prof(za) < 0.1 and prof(zb) < 0.1:
                continue
            q = [hull(th - 0.012, za, 0.975), hull(th + 0.012, za, 0.975), hull(th + 0.012, zb, 0.975), hull(th - 0.012, zb, 0.975)]
            out = V((math.cos(th), math.sin(th), 0.0))
            poly(m, q, GI, out)
            poly(m, q, GI, -out)
    # The keel corridor along the bottom: a three-chord lattice from ring to ring.
    live = [z for z in zs if prof(z) > 0.2]
    for za, zb in zip(live, live[1:]):
        ya, yb = -RY * prof(za) * 0.93, -RY * prof(zb) * 0.93
        lattice(m, [(0, ya + 3.0, za), (2.0, ya, za), (-2.0, ya, za)], [(0, yb + 3.0, zb), (2.0, yb, zb), (-2.0, yb, zb)], GI, 2, t=0.4, lace=0.25)
    return m


def seeded(name):
    return np.random.default_rng(zlib.crc32(("cargo_hull:" + name).encode()))


# ---- small blocks

def tube(m, x, y, z0, z1, r0, r1, k, n=10, cap0=None, cap1=None):
    """A frustum along Z about (x, y)."""
    a = [V((x + r0 * math.cos(2 * math.pi * i / n), y + r0 * math.sin(2 * math.pi * i / n), z0)) for i in range(n)]
    b = [V((x + r1 * math.cos(2 * math.pi * i / n), y + r1 * math.sin(2 * math.pi * i / n), z1)) for i in range(n)]
    for i in range(n):
        j = (i + 1) % n
        poly(m, [a[i], a[j], b[j], b[i]], k, V(((a[i] + a[j])[0] / 2 - x, (a[i] + a[j])[1] / 2 - y, (r0 - r1) * 0.5)))
    if cap0 is not None:
        poly(m, a, cap0, (0, 0, -1 if z0 < z1 else 1))
    if cap1 is not None:
        poly(m, b, cap1, (0, 0, 1 if z0 < z1 else -1))


def lattice(m, a, b, k, panels, t=0.5, lace=0.25):
    """A lattice girder: chords from each point of a to the same of b, laced zigzag between neighbouring chords."""
    a, b = [V(p) for p in a], [V(p) for p in b]
    n = len(a)
    for p, q in zip(a, b):
        beam(m, p, q, k, t)
    for c in range(n):
        d = (c + 1) % n
        if n == 2 and c == 1:
            break
        for i in range(panels):
            u0, u1 = i / panels, (i + 1) / panels
            p0, p1 = (a[c], a[d]) if i % 2 == 0 else (a[d], a[c])
            q0, q1 = (b[c], b[d]) if i % 2 == 0 else (b[d], b[c])
            beam(m, p0 + (q0 - p0) * u0, p1 + (q1 - p1) * u1, k, lace)


def rail(m, p, q, k, h=1.1, step=2.5, t=0.08):
    """A light handrail from p to q: two rails and a post every step."""
    p, q = V(p), V(q)
    beam(m, p + UP * h, q + UP * h, k, t)
    beam(m, p + UP * h * 0.5, q + UP * h * 0.5, k, t * 0.7)
    n = max(1, int(np.linalg.norm(q - p) / step))
    for i in range(n + 1):
        at = p + (q - p) * i / n
        beam(m, at, at + UP * h, k, t)


def ladder(m, p, q, k, out, w=0.6, step=0.5):
    """A ladder from p up to q, its rungs across the horizontal at right angles to out."""
    p, q, out = V(p), V(q), V(out)
    side = np.cross(UP, out)
    side = side / np.linalg.norm(side) * w / 2
    beam(m, p - side, q - side, k, 0.07)
    beam(m, p + side, q + side, k, 0.07)
    n = max(1, int(np.linalg.norm(q - p) / step))
    for i in range(1, n):
        at = p + (q - p) * i / n
        beam(m, at - side, at + side, k, 0.05)


def taper_box(m, x, y0, y1, z0, z1, f, k):
    """A box whose far end (z1) is drawn in to f of its width and height about its middle."""
    cy = (y0 + y1) / 2
    a = [(-x, y0, z0), (x, y0, z0), (x, y1, z0), (-x, y1, z0)]
    b = [(-x * f[0], cy + (y0 - cy) * f[1], z1), (x * f[0], cy + (y0 - cy) * f[1], z1), (x * f[0], cy + (y1 - cy) * f[1], z1), (-x * f[0], cy + (y1 - cy) * f[1], z1)]
    outs = [(0, -1, 0), (1, 0, 0), (0, 1, 0), (-1, 0, 0)]
    for i in range(4):
        j = (i + 1) % 4
        poly(m, [a[i], a[j], b[j], b[i]], k, outs[i])
    poly(m, b, k, (0, 0, 1 if z1 > z0 else -1))


# ---- the fins

FIN = 0.75          # the H tail at three quarters of its first size, about the stern
FIN_SPAN = 86.0 * FIN


def fin_z(z, pivot=280.0):
    return pivot + (z - pivot) * FIN

SECTION = [(0.0, 0.0), (0.08, 0.7), (0.25, 1.0), (0.6, 1.0), (0.85, 0.55), (1.0, 0.0)]


TIP = 48.0          # a cross tail's fins stop under the envelope's greatest radius, RY
RUDDER = 14.0       # the rudder's chord, drawn as a dark hinge line
SLAB = [(0.0, 0.0), (0.04, 0.7), (0.12, 1.0), (0.8, 1.0), (0.93, 0.55), (1.0, 0.0)]
# The cross tails, one rolled per hull: a fin's (leading z, trailing z) at the share f of its span, e = sqrt(1 - f * f).
TAILS = {
    "fins": lambda f, e: (312.0 - 62.0 * e, 322.0 - 6.0 * (1 - e)),        # rounded
    "fins_flat": lambda f, e: (210.0 + 75.0 * f, 320.0),                   # a long raked edge under a flat top
    "fins_steep": lambda f, e: (245.0 + 40.0 * f, 322.0),                  # short and upright
    "fins_long": lambda f, e: (195.0 + 75.0 * f, 338.0),                   # its rudder past the stern
    "fins_swept": lambda f, e: (215.0 + 75.0 * f, 300.0 + 28.0 * f),       # the rudder raked aft
    "fins_arc": lambda f, e: (222.0 + 55.0 * (1 - e), 320.0),              # a flat top over a rounded leading edge
}


def fin_specs(kind):
    """A tail's fins, each as (origin, span axis, thickness axis, stations of span, leading z, trailing z,
    thickness). A TAILS kind is four fins in a cross. "fins_h" is a tailplane each side with an end plate on its
    tip, which leaves the deck's approach over the stern clear."""
    specs = []
    if kind in TAILS:
        for q in range(4):
            phi = math.pi / 2 * q
            d = V((math.cos(phi), math.sin(phi), 0.0))
            st = []
            for f in (0.05, 0.3, 0.55, 0.75, 0.9, 0.97, 0.995):
                e = math.sqrt(1.0 - f * f)
                le, te = TAILS[kind](f, e)
                st.append((TIP * f, le, te, 3.0 * min(1.0, e / 0.5) if kind == "fins" else 3.0))
            specs.append((V((0.0, 0.0, 0.0)), d, V((-d[1], d[0], 0.0)), st))
        return specs
    for s in (-1, 1):
        plane = [(FIN_SPAN * f, fin_z(222.0 + 40.0 * f * f), fin_z(312.0 - 6.0 * f * f), (6.0 - 3.0 * f) * FIN) for f in (0.05, 0.35, 0.65, 0.85, 1.0)]
        specs.append((V((0.0, 0.0, 0.0)), V((s, 0.0, 0.0)), V((0.0, 1.0, 0.0)), plane))
        plate = []
        for h in (-34.0, -30.0, -20.0, 0.0, 20.0, 30.0, 34.0):
            e = math.sqrt(1.0 - (h / 35.0) ** 2)
            plate.append((h * FIN, fin_z(262.0 + 28.0 * (1 - e), 290.0), fin_z(318.0 - 10.0 * (1 - e), 290.0), (0.6 + 2.4 * e) * FIN))
        specs.append((V((s * FIN_SPAN, 0.0, 0.0)), V((0.0, 1.0, 0.0)), V((s, 0.0, 0.0)), plate))
    return specs


def fin(m, spec, k, coarse=False, sec=SECTION, hinge=0.0):
    """One fin lofted through its stations on a symmetric section, flat over its middle, closed at both ends.
    hinge draws a rudder's hinge line that far ahead of the trailing edge, on both faces."""
    o, d, p, stations = spec
    if coarse:
        sec = [(0.0, 0.0), (0.3, 1.0), (1.0, 0.0)]
        stations = [stations[0], stations[len(stations) // 2], stations[-1]]
    loops = []
    for h, le, te, t in stations:
        at = lambda c, w, sign: o + d * h + p * (sign * t / 2 * w) + V((0.0, 0.0, le + (te - le) * c))
        loops.append([at(c, w, 1) for c, w in sec] + [at(c, w, -1) for c, w in sec[-2:0:-1]])
    for a, b in zip(loops, loops[1:]):
        mid = (sum(a) + sum(b)) / (len(a) + len(b))
        for i in range(len(a)):
            j = (i + 1) % len(a)
            q = [a[i], a[j], b[j], b[i]]
            poly(m, q, k, sum(q) / 4 - mid)
    poly(m, loops[0], k, -d)
    poly(m, loops[-1], k, d)
    if hinge and not coarse:
        def line(station, sign):
            h, le, te, t = station
            out = []
            for z in (te - hinge - 0.8, te - hinge):
                c = (z - le) / (te - le)
                if c < 0.1:
                    return None
                w = next(w0 + (w1 - w0) * (c - c0) / (c1 - c0) for (c0, w0), (c1, w1) in zip(sec, sec[1:]) if c <= c1)
                out.append(o + d * h + p * (sign * (t / 2 * w + 0.06)) + V((0.0, 0.0, z)))
            return out
        for a, b in zip(stations, stations[1:]):
            for sign in (1, -1):
                qa, qb = line(a, sign), line(b, sign)
                if qa and qb:
                    poly(m, [qa[0], qa[1], qb[1], qb[0]], DK, p * sign)


def fins(kind):
    m = Mesh()
    for spec in fin_specs(kind):
        if kind in TAILS:
            fin(m, spec, CV, sec=SLAB, hinge=RUDDER)
        else:
            fin(m, spec, CV)
    return m


# ---- the keel gallery, the cargo hold and the control car

GAL = dict(x=13.0, y0=-62.0, y1=-48.0, z0=-210.0, z1=150.0)
HOLD = dict(x=24.0, y0=-83.0, y1=-61.5, z0=-32.0, z1=32.0)     # amidships, under the hull's centre of lift
CAR = dict(x=7.0, y0=-54.0, y1=-45.0, z0=-284.0, z1=-240.0)


def gallery(m):
    x, y0, y1, z0, z1 = GAL["x"], GAL["y0"], GAL["y1"], GAL["z0"], GAL["z1"]
    box(m, -x, x, y0, y1, z0, z1, PL, top=True, bottom=True)
    taper_box(m, x, y0, y1, z0, z0 - 24.0, (0.45, 0.6), PL)
    taper_box(m, x, y0, y1, z1, z1 + 24.0, (0.45, 0.6), PL)
    for s in (-1, 1):
        out = (s, 0, 0)
        # The girder frame: a post each 10 m bay, the two chords, and a diagonal in every other bay.
        for i, z in enumerate(np.arange(z0, z1 + 0.1, 10.0)):
            K.obox(m, (s * x, y0, z), out, -0.35, 0.35, 0, y1 - y0, 0, 0.45, ST)
            if i % 2 == 0 and z + 10 <= z1:
                beam(m, (s * (x + 0.3), y0 + 0.5, z), (s * (x + 0.3), y1 - 4.2, z + 10), ST, 0.3)
        for y in (y0, y1 - 0.6):
            K.obox(m, (s * x, y, (z0 + z1) / 2), out, -(z1 - z0) / 2, (z1 - z0) / 2, 0, 0.6, 0, 0.55, ST)
        # A window in each bay under the top chord, and the cargo doors: a proud leaf on a rail, cross-braced.
        for z in np.arange(z0 + 5.0, z1, 10.0):
            if HOLD["z0"] - 4 < z < HOLD["z1"] + 4:
                continue
            K.face_on(m, (s * x, y1 - 3.6, z), out, -3.9, 3.9, -0.25, 2.45, ST, lift=0.03)
            K.face_on(m, (s * x, y1 - 3.6, z), out, -3.6, 3.6, 0, 2.2, GL, lift=0.05)
            K.face_on(m, (s * x, y1 - 3.6, z), out, -0.1, 0.1, 0, 2.2, ST, lift=0.07)
        for z in np.arange(z0 + 30.0, z1 - 20.0, 40.0):
            if HOLD["z0"] - 12 < z < HOLD["z1"] + 12:
                continue
            c = (s * x, y0 + 0.9, z)
            K.obox(m, c, out, -8.0, 8.0, 0, 8.6, 0.1, 0.4, ST)
            K.face_on(m, c, out, -7.4, 7.4, 0.5, 8.0, DK, lift=0.42)
            K.obox(m, (s * x, y0 + 9.6, z), out, -17.0, 17.0, 0, 0.35, 0, 0.6, ST)
            for a, b in (((-7.4, 0.5), (7.4, 8.0)), ((7.4, 0.5), (-7.4, 8.0))):
                beam(m, (s * (x + 0.5), y0 + 0.9 + a[1], z + a[0] * s), (s * (x + 0.5), y0 + 0.9 + b[1], z + b[0] * s), ST, 0.3)
        # A catwalk under the doors with its rail, and the struts up to the envelope.
        box(m, x if s > 0 else -x - 2.2, x + 2.2 if s > 0 else -x, y0 + 0.2, y0 + 0.4, z0, z1, ST, bottom=True)
        rail(m, (s * (x + 2.1), y0 + 0.4, z0), (s * (x + 2.1), y0 + 0.4, z1), ST, step=5.0, t=0.1)
        for z in np.arange(z0 + 10.0, z1 + 0.1, 20.0):
            beam(m, (s * (x - 1.0), y1, z), (s * 22.0, under(22.0, z) + 0.6, z), ST, 0.7)
            beam(m, (s * 5.0, y1, z), (s * 5.0, under(5.0, z) + 0.6, z), ST, 0.5)
    for z in (-180.0, -60.0, 20.0, 130.0):
        ladder(m, (x + 2.0, y0 + 0.4, z), (x + 2.0, y1, z), ST, (1, 0, 0))


def hold(m):
    x, y0, y1, z0, z1 = HOLD["x"], HOLD["y0"], HOLD["y1"], HOLD["z0"], HOLD["z1"]
    box(m, -x, x, y0, y1, z0, z1, ST, top=True, bottom=True)
    faces = [((s * x, y0, (z0 + z1) / 2), (s, 0, 0), (z1 - z0) / 2) for s in (-1, 1)] + [((0, y0, z), (0, 0, s), x) for z, s in ((z0, -1), (z1, 1))]
    for c, out, half in faces:
        # Ribbed plating between corner posts, a sill and a head rail.
        for u in np.arange(-half + 4.0, half - 1.0, 4.0):
            K.obox(m, c, out, u - 0.2, u + 0.2, 0, y1 - y0, 0, 0.3, ST)
        for u in (-half, half):
            K.obox(m, c, out, u - 0.5, u + 0.5, 0, y1 - y0, 0, 0.6, FS)
        for v in (0.0, y1 - y0 - 0.7):
            K.obox(m, c, out, -half, half, v, v + 0.7, 0, 0.5, FS)
    for s in (-1, 1):
        # A loading door each side with its rail, and the hangers up to the gallery.
        c = (s * x, y0 + 1.5, (z0 + z1) / 2)
        K.obox(m, c, (s, 0, 0), -9.0, 9.0, 0, 14.0, 0.3, 0.7, PL)
        K.obox(m, (s * x, y0 + 16.0, (z0 + z1) / 2), (s, 0, 0), -19.0, 19.0, 0, 0.5, 0.3, 0.9, FS)
        for z in np.arange(z0 + 4.0, z1, 14.0):
            beam(m, (s * x, y1, z), (s * GAL["x"], GAL["y0"] + 4.0, z), ST, 0.6)
    # The bay in the floor, shut: two leaves with their frame.
    cz = (z0 + z1) / 2
    for u0, u1 in ((-9.0, -0.1), (0.1, 9.0)):
        K.obox(m, (0, y0, cz), (0, -1, 0), u0, u1, -8.0, 8.0, 0, 0.25, PL)
    for a in (-1, 1):
        K.obox(m, (0, y0, cz), (0, -1, 0), -9.6, 9.6, a * 8.3 - 0.3, a * 8.3 + 0.3, 0, 0.5, FS)
        K.obox(m, (0, y0, cz), (0, -1, 0), a * 9.3 - 0.3, a * 9.3 + 0.3, -8.6, 8.6, 0, 0.5, FS)


def control_car(m):
    x, y0, y1, z0, z1 = CAR["x"], CAR["y0"], CAR["y1"], CAR["z0"], CAR["z1"]
    box(m, -x, x, y0, y1, z0 + 12.0, z1 - 6.0, PL, top=True, bottom=True)
    taper_box(m, x, y0, y1, z0 + 12.0, z0, (0.5, 0.65), PL)
    taper_box(m, x, y0, y1, z1 - 6.0, z1, (0.6, 0.7), PL)
    for s in (-1, 1):
        for z in np.arange(z0 + 14.0, z1 - 8.0, 4.0):
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -1.8, 1.8, -0.2, 2.6, ST, lift=0.02)
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -1.6, 1.6, 0, 2.4, GL, lift=0.04)
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -0.06, 0.06, 0, 2.4, ST, lift=0.06)
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -1.6, 1.6, 1.5, 1.62, ST, lift=0.06)
        for z in (z0 + 14.0, z1 - 8.0):
            beam(m, (s * (x - 0.5), y1, z), (s * 12.0, under(12.0, z) + 0.5, z), ST, 0.5)
    # The bridge windows wrap the bow's taper.
    for s in (-1, 1):
        a, b = (s * x, y0 + 4.6, z0 + 12.0), (s * x * 0.5, (y0 + y1) / 2 + 0.6, z0)
        a, b = V(a), V(b)
        # The wrapped pane and its frame: a casing behind the glass, four posts and a transom over it, all flat.
        strip = lambda t0, t1, v0, v1, k, off: poly(m, [a + (b - a) * t + V((s * off, (2.4 - 0.8 * t) * v, 0)) for t, v in ((t0, v0), (t1, v0), (t1, v1), (t0, v1))], k, (s, 0, -0.5))
        strip(-0.02, 1.02, -0.08, 1.08, ST, 0.03)
        strip(0.0, 1.0, 0.0, 1.0, GL, 0.05)
        for t in (0.2, 0.4, 0.6, 0.8):
            strip(t - 0.012, t + 0.012, 0.0, 1.0, ST, 0.07)
        strip(0.0, 1.0, 0.62, 0.67, ST, 0.07)
    # The bridge's own windows in the nose: a row ahead and a lower row to look down the approach.
    cy = (y0 + y1) / 2
    K.face_on(m, (0, cy, z0), (0, 0, -1), -3.1, 3.1, -2.5, 2.5, ST, lift=0.02)
    for dx in (-2.0, 0.0, 2.0):
        K.face_on(m, (dx, cy, z0), (0, 0, -1), -0.9, 0.9, 0.2, 2.3, GL, lift=0.04)
        K.face_on(m, (dx, cy, z0), (0, 0, -1), -0.9, 0.9, -2.3, -0.1, GL, lift=0.04)
        K.face_on(m, (dx, cy, z0), (0, 0, -1), -0.05, 0.05, -2.3, 2.3, ST, lift=0.06)
    ladder(m, (0.0, y1, z1 - 3.0), (0.0, under(0.0, z1 - 3.0), z1 - 3.0), ST, (0, 0, 1))
    # The walkway from the car aft to the gallery.
    box(m, -1.0, 1.0, y0 + 0.5, y0 + 0.7, z1, GAL["z0"] - 24.0, ST, bottom=True)
    for s in (-1, 1):
        rail(m, (s * 1.0, y0 + 0.7, z1), (s * 1.0, y0 + 0.7, GAL["z0"] - 24.0), ST, t=0.08)


# ---- the engines: four a side on outriggers, pushers

ENG_Z = [-150.0, -50.0, 60.0, 165.0]
ENG_Y = -26.0
ENG_HALF = 9.0


def engine_at(side, n):
    """The nacelle's middle: side -1 port (l), 1 starboard (r); n from 0 at the bow."""
    z = ENG_Z[n]
    return V((side * (RX * prof(z) + 14.0), ENG_Y, z))


def engine_name(side, n):
    return "%seng%d" % ("l" if side < 0 else "r", n + 1)


def nacelle(side, n):
    m = Mesh()
    x, y, z = engine_at(side, n)
    k = prof(z)
    tube(m, x, y, z - ENG_HALF - 1.6, z - ENG_HALF, 2.2, 4.0, FP, 12, cap0=DK)
    tube(m, x, y, z - ENG_HALF, z - 2.0, 4.0, 4.3, FP, 12)
    tube(m, x, y, z - 2.0, z + 5.0, 4.3, 3.4, FS, 12)
    tube(m, x, y, z + 5.0, z + ENG_HALF, 3.4, 1.6, FS, 12, cap1=FS)
    for i in range(6):
        # Cowl bands and the exhaust stubs along the top.
        beam(m, (x - 1.2, y + 3.5, z - 7.0 + i * 1.3), (x - 2.4, y + 5.0, z - 6.4 + i * 1.3), CA, 0.35)
        beam(m, (x + 1.2, y + 3.5, z - 7.0 + i * 1.3), (x + 2.4, y + 5.0, z - 6.4 + i * 1.3), CA, 0.35)
    box(m, x - 1.6, x + 1.6, y - 6.4, y - 3.2, z - 8.0, z - 2.0, FS, bottom=True)  # the radiator
    K.face_on(m, (x, y - 5.2, z - 8.0), (0, 0, -1), -1.4, 1.4, -1.0, 1.0, DK, lift=0.03)
    # The outrigger: two struts to the flank, one up to the envelope, a walkway along the lower one.
    x0, y0 = side * RX * k * 0.86, -RY * k * 0.5
    beam(m, (x0, y0, z - 5.0), (x - side * 3.0, y, z - 4.0), FS, 0.8)
    beam(m, (x0, y0, z + 5.0), (x - side * 3.0, y, z + 4.0), FS, 0.8)
    yu = y0 + 34.0   # the upper strut meets the envelope above the waist
    beam(m, (side * RX * k * 0.985 * math.sqrt(1.0 - (yu / (RY * k)) ** 2), yu, z), (x - side * 1.0, y + 3.0, z), FS, 0.6)   # ends inside the cowl, which is 4 m in radius here
    lattice(m, [(x0, y0, z - 5.0), (x0, y0, z + 5.0)], [(x - side * 3.0, y, z - 4.0), (x - side * 3.0, y, z + 4.0)], FG, 6, t=0.2, lace=0.2)
    return m


def propeller(side, n):
    m = Mesh()
    x, y, z = engine_at(side, n)
    zh = z + ENG_HALF
    tube(m, x, y, zh, zh + 1.8, 1.4, 0.2, FS, 8, cap1=FS)
    for i in range(3):
        b = Mesh()
        box(b, -0.55, 0.55, 0.9, 7.4, -0.12, 0.12, FS, top=True, bottom=True)
        put(m, b, rot(rz=120.0 * i) @ rot(ry=18.0), (x, y, zh + 0.6))
    return m


def nacelle_wreck(side, n):
    rng = seeded("wreck%d%d" % (side, n))
    m = A.charred(nacelle(side, n), rng, 0.8)
    x, y, z = engine_at(side, n)
    b = Mesh()
    box(b, -0.5, 0.5, 0.9, 5.0, -0.12, 0.12, CH, top=True, bottom=True)
    put(m, b, rot(rz=200.0) @ rot(rx=35.0), (x, y, z + ENG_HALF + 0.4))
    put(m, b, rot(rz=75.0) @ rot(rx=-20.0), (x, y, z + ENG_HALF + 0.4))
    return m


# ---- the turrets: a seat in near0, a cupola that traverses about the vertical, twin guns that elevate

def turret_seats():
    """(traverse pivot, up or down) of each turret: two on the envelope's back, two under the gallery."""
    return [(V((0.0, RY * prof(-150.0) - 0.4, -150.0)), 1), (V((0.0, RY * prof(150.0) - 0.4, 150.0)), 1),
            (V((0.0, GAL["y0"], -205.0)), -1), (V((0.0, GAL["y0"], 140.0)), -1)]


def turret_rig(i):
    p, up = turret_seats()[i]
    return {"turret%d_at" % i: tuple(p + UP * up * 1.6), "gun%d_at" % i: tuple(p + UP * up * 3.0), "firepoint%d" % i: tuple(p + UP * up * 3.0 + V((0.0, 0.0, -6.5)))}


def turret_seat(m, i):
    p, up = turret_seats()[i]
    y0, y1 = sorted((p[1], p[1] + up * 1.6))
    A.frustum(m, p[0], p[2], 3.6, 3.2, y0, y1, 14, ST, top=ST)
    if up < 0:
        K.cylinder(m, p[0], p[2], 3.6, y0 - 0.01, y0, 14, ST, bottom=ST)


def turret_cupola(i):
    m = Mesh()
    p, up = turret_seats()[i]
    y0, y1 = sorted((p[1] + up * 1.6, p[1] + up * 4.4))
    r0, r1 = (2.7, 1.7) if up > 0 else (1.7, 2.7)
    A.frustum(m, p[0], p[2], r0, r1, y0, y1, 12, FP, top=FP)
    if up < 0:
        K.cylinder(m, p[0], p[2], r0, y0 - 0.01, y0, 12, FP, bottom=FP)
    K.face_on(m, (p[0], p[1] + up * 3.0, p[2] - 2.25), (0, 0, -1), -1.2, 1.2, -0.5, 0.5, DK, lift=0.05)
    return m


def turret_wreck(i):
    """The burnt cupola a dead turret leaves on its seat, its guns gone."""
    return A.charred(turret_cupola(i), seeded("turretwreck%d" % i), 0.8)


def turret_guns(i):
    m = Mesh()
    p, up = turret_seats()[i]
    y = p[1] + up * 3.0
    for dx in (-0.6, 0.6):
        tube(m, p[0] + dx, y, p[2] - 1.5, p[2] - 4.4, 0.22, 0.2, FS, 8)
        tube(m, p[0] + dx, y, p[2] - 4.4, p[2] - 6.5, 0.13, 0.11, CA, 6, cap1=DK)
    box(m, p[0] - 1.0, p[0] + 1.0, y - 0.35, y + 0.35, p[2] - 2.6, p[2] - 1.2, FS, bottom=True)
    return m


# ---- the fittings

HOOK_SIDE = (85.1, -73.0, 46.3)       # cargozep2's own hookpoint
HOOK_TRAPEZE = (0.0, -96.5, 0.0)
HOOK_STERN = (0.0, -28.2, 375.0)
DECK_Y, DECK_Z0, DECK_Z1, DECK_X = 52.0, -90.0, 110.0, 15.0
DECKPOINT = (0.0, DECK_Y + 0.6, 80.0)


def hook_block(m, at, top):
    """The folding arm from top down to its hoop, after the Pandora's: two box segments through an elbow, a
    scissor brace mirroring them, and a closed triangular hoop whose bar is at at."""
    x, y, z = at
    apex = y + 2.4
    drop = top - apex
    e, ym = min(0.3 * drop, 5.0), (top + apex) / 2
    box(m, x - 1.0, x + 1.0, top - 0.3, top, z - 1.6, z + 1.6, FS, bottom=True)
    beam(m, (x, top, z), (x, ym, z + e), FS, 0.9)
    beam(m, (x, ym, z + e), (x, apex, z), FS, 0.7)
    beam(m, (x, top, z), (x, ym, z - e), FG, 0.35)
    beam(m, (x, ym, z - e), (x, apex, z), FG, 0.35)
    beam(m, (x, ym, z - e), (x, ym, z + e), CA, 0.15)
    for a, b in (((0.0, apex), (1.6, y)), ((1.6, y), (-1.6, y)), ((-1.6, y), (0.0, apex))):
        beam(m, (x + a[0], a[1], z), (x + b[0], b[1], z), FS, 0.24)


def crane_side():
    m = Mesh()
    x, y, z = HOOK_SIDE
    gx = GAL["x"]
    # A bracket off the gallery, the mast up into the envelope, the cab, and the lattice jib out to starboard.
    box(m, gx, gx + 8.0, GAL["y0"] - 0.6, GAL["y0"], z - 5.0, z + 5.0, FS, bottom=True)
    for dz in (-4.0, 4.0):
        beam(m, (gx, GAL["y0"] - 6.0, z + dz), (gx + 8.0, GAL["y0"] - 0.6, z + dz), FS, 0.5)
    mx = gx + 4.0
    lattice(m, [(mx - 1.2, GAL["y0"], z - 1.2), (mx + 1.2, GAL["y0"], z - 1.2), (mx + 1.2, GAL["y0"], z + 1.2), (mx - 1.2, GAL["y0"], z + 1.2)],
            [(mx - 1.2, under(mx, z) + 0.5, z - 1.2), (mx + 1.2, under(mx, z) + 0.5, z - 1.2), (mx + 1.2, under(mx, z) + 0.5, z + 1.2), (mx - 1.2, under(mx, z) + 0.5, z + 1.2)], FG, 5, t=0.4)
    box(m, mx - 3.0, mx + 3.0, -56.0, -51.0, z - 3.5, z + 3.5, FP, top=True, bottom=True)
    for s in (-1, 1):
        K.face_on(m, (mx, -53.0, z + s * 3.5), (0, 0, s), -2.2, 2.2, 0, 1.4, GL, lift=0.04)
    K.face_on(m, (mx + 3.0, -53.0, z), (1, 0, 0), -2.6, 2.6, 0, 1.4, GL, lift=0.04)
    jy0, jy1, tip = -57.5, -50.5, x + 1.2
    lattice(m, [(mx + 3.0, jy1, z - 1.6), (mx + 3.0, jy1, z + 1.6), (mx + 3.0, jy0, z + 1.6), (mx + 3.0, jy0, z - 1.6)],
            [(tip, -51.6, z - 0.5), (tip, -51.6, z + 0.5), (tip, -52.8, z + 0.5), (tip, -52.8, z - 0.5)], FG, 14, t=0.45)
    for dz in (-30.0, 30.0):
        zz = z + dz
        beam(m, (40.0, under(40.0, zz) + 0.3, zz), (tip - 1.0, -51.4, z), CA, 0.2)
    beam(m, (mx, under(mx, z) + 0.5, z), (tip - 1.0, -51.4, z), CA, 0.2)
    K.spoked(m, (x, -52.2, z), 1.0, FS, n=12, spokes=4, t=0.14)
    walk = [(mx + 3.0, jy0 + 0.3, z - 0.5), (mx + 3.0, jy0 + 0.3, z + 0.5), (tip - 2.0, -52.6, z + 0.5), (tip - 2.0, -52.6, z - 0.5)]   # the walkway along the jib
    poly(m, walk, FS, (0, 1, 0))
    poly(m, walk, FS, (0, -1, 0))
    rail(m, walk[0], walk[3], FS, step=4.0)
    hook_block(m, HOOK_SIDE, -52.2)
    return m


def crane_trapeze():
    m = Mesh()
    x, y, z = HOOK_TRAPEZE
    fy = HOLD["y0"]
    # The bay open: the dark opening, its frame, the two leaves hanging, and the winch gantry inside.
    K.face_on(m, (0, fy, z), (0, -1, 0), -9.0, 9.0, -8.0, 8.0, DK, lift=0.3)
    for s in (-1, 1):
        leaf = Mesh()
        box(leaf, -0.2, 0.2, -8.9, 0.0, -8.0, 8.0, FP, top=True, bottom=True)
        for dz in np.arange(-6.0, 6.1, 4.0):
            box(leaf, -0.5, 0.5, -8.9, 0.0, dz - 0.15, dz + 0.15, FS, bottom=True)
        put(m, leaf, rot(rz=s * 8.0), (s * 9.4, fy, z))
        beam(m, (s * 9.4, fy - 0.5, z - 7.0), (s * 9.4, fy - 0.5, z + 7.0), FS, 0.4)
    K.wheel(m, (0, fy - 1.0, z), 1.1, 5.0, FG, 12)
    for s in (-1, 1):
        box(m, s * 3.4 - 0.3, s * 3.4 + 0.3, fy - 2.2, fy + 0.1, z - 1.0, z + 1.0, FS, bottom=True)
        # The trapeze: two short A-frames to a bar, short enough that the winch draws a hooked plane into the bay.
        beam(m, (s * 5.0, fy, z - 6.0), (s * 3.6, fy - 9.0, z), FS, 0.5)
        beam(m, (s * 5.0, fy, z + 6.0), (s * 3.6, fy - 9.0, z), FS, 0.5)
        beam(m, (s * 4.3, fy - 4.5, z - 3.0), (s * 4.3, fy - 4.5, z + 3.0), FS, 0.3)
    beam(m, (-4.6, fy - 9.0, z), (4.6, fy - 9.0, z), FS, 0.6)
    lattice(m, [(-4.6, fy - 9.0, z), (-4.3, fy - 4.5, z - 3.0)], [(4.6, fy - 9.0, z), (4.3, fy - 4.5, z - 3.0)], FG, 6, t=0.2, lace=0.2)
    hook_block(m, HOOK_TRAPEZE, fy - 1.0)
    return m


def crane_stern():
    m = Mesh()
    x, y, z = HOOK_STERN
    z0, z1 = 300.0, z + 1.0
    # A three-chord lattice boom out of the tail cone, a planked gangway along its top chord, a platform at its
    # end and a ladder down beside the cable.
    lattice(m, [(0, 6.0, z0), (5.0, -4.0, z0), (-5.0, -4.0, z0)], [(0, 2.4, z1), (0.9, 0.6, z1), (-0.9, 0.6, z1)], FG, 12, t=0.6, lace=0.3)
    gy0, gy1 = 7.0, 2.9
    n = 12
    for i in range(n):
        za, zb = z0 - 6.0 + (z1 - 3.0 - (z0 - 6.0)) * i / n, z0 - 6.0 + (z1 - 3.0 - (z0 - 6.0)) * (i + 1) / n
        ya, yb = gy0 + (gy1 - gy0) * i / n, gy0 + (gy1 - gy0) * (i + 1) / n
        for q, k, o in (([(-1.1, ya, za), (1.1, ya, za), (1.1, yb, zb), (-1.1, yb, zb)], DE, (0, 1, 0)),
                        ([(-1.1, ya - 0.2, za), (1.1, ya - 0.2, za), (1.1, yb - 0.2, zb), (-1.1, yb - 0.2, zb)], FS, (0, -1, 0))):
            poly(m, q, k, o)
        for s in (-1, 1):
            rail(m, (s * 1.1, ya, za), (s * 1.1, yb, zb), FS, step=3.2)
    # The hatch the gangway starts at, where it leaves the cone.
    K.obox(m, (0, gy0, z0 - 6.0), (0, 0, 1), -1.0, 1.0, 0, 2.2, -0.3, 0.3, FS)
    K.face_on(m, (0, gy0, z0 - 6.0), (0, 0, 1), -0.8, 0.8, 0.1, 2.0, DK, lift=0.32)
    box(m, -2.6, 2.6, gy1 - 0.3, gy1 - 0.1, z1 - 3.0, z1 + 3.0, FS, top=False, bottom=True)
    poly(m, [(-2.6, gy1 - 0.1, z1 - 3.0), (2.6, gy1 - 0.1, z1 - 3.0), (2.6, gy1 - 0.1, z1 + 3.0), (-2.6, gy1 - 0.1, z1 + 3.0)], DE, (0, 1, 0))
    rail(m, (-2.6, gy1 - 0.1, z1 + 3.0), (2.6, gy1 - 0.1, z1 + 3.0), FS)
    for s in (-1, 1):
        rail(m, (s * 2.6, gy1 - 0.1, z1 - 3.0), (s * 2.6, gy1 - 0.1, z1 + 3.0), FS)
    K.spoked(m, (0.0, 1.6, z), 0.9, FS, n=12, spokes=4, t=0.14)
    ladder(m, (1.4, y + 1.0, z), (1.4, gy1 - 0.1, z), FS, (0, 0, 1))
    beam(m, (1.4, y + 1.0, z), (0.4, y + 3.6, z), FS, 0.12)
    hook_block(m, HOOK_STERN, 1.6)
    return m


def deck():
    m = Mesh()
    y, z0, z1, hx = DECK_Y, DECK_Z0, DECK_Z1, DECK_X
    poly(m, [(-hx, y, z0), (hx, y, z0), (hx, y, z1), (-hx, y, z1)], DE, (0, 1, 0))
    box(m, -hx, hx, y - 0.5, y, z0, z1, FS, top=False, bottom=True)
    # The round-down aft, the cross-beams and the trusses down to the envelope.
    poly(m, [(-hx, y, z1), (hx, y, z1), (hx, y - 3.4, z1 + 9.0), (-hx, y - 3.4, z1 + 9.0)], DE, (0, 1, 0.4))
    poly(m, [(-hx, y - 0.5, z1), (hx, y - 0.5, z1), (hx, y - 3.9, z1 + 9.0), (-hx, y - 3.9, z1 + 9.0)], FS, (0, -1, -0.4))
    for z in np.arange(z0, z1 + 0.1, 10.0):
        beam(m, (-hx - 3.0, y - 0.9, z), (hx + 3.0, y - 0.9, z), FS, 0.8)
        for s in (-1, 1):
            top = hull(math.pi / 2 - s * 0.42, z)
            beam(m, (s * (hx - 1.0), y - 1.3, z), tuple(top), FS, 0.5)
            beam(m, (s * 4.0, y - 1.3, z), (s * 4.0, RY * prof(z) * 0.995, z), FS, 0.4)
            if z + 10.0 <= z1:
                beam(m, (s * (hx - 1.0), y - 1.3, z), tuple(hull(math.pi / 2 - s * 0.42, z + 10.0)), FG, 0.3)
    # The side catwalks with their rails, the painted lines, the lift, the arrestor wires on their sheave posts.
    for s in (-1, 1):
        box(m, s * hx if s > 0 else -hx - 3.0, hx + 3.0 if s > 0 else -hx, y - 1.5, y - 1.3, z0, z1, FS, bottom=True)
        rail(m, (s * (hx + 3.0), y - 1.3, z0), (s * (hx + 3.0), y - 1.3, z1), FS, step=5.0, t=0.1)
        K.face_on(m, (s * (hx - 0.8), y, (z0 + z1) / 2), (0, 1, 0), -0.25, 0.25, -(z1 - z0) / 2 + 2.0, (z1 - z0) / 2 - 2.0, WH, lift=0.03)
    K.face_on(m, (0, y, (z0 + z1) / 2), (0, 1, 0), -0.4, 0.4, -(z1 - z0) / 2 + 2.0, (z1 - z0) / 2 - 2.0, WH, lift=0.03)
    for z in np.arange(z0 + 20.0, z1 - 10.0, 20.0):
        K.face_on(m, (0, y, z), (0, 1, 0), -3.0, 3.0, -0.2, 0.2, WH, lift=0.03)
    K.face_on(m, (0, y, -55.0), (0, 1, 0), -7.0, 7.0, -8.0, 8.0, FP, lift=0.03)
    for a in (-1, 1):
        K.face_on(m, (0, y, -55.0 + a * 8.0), (0, 1, 0), -7.2, 7.2, -0.15, 0.15, DK, lift=0.05)
        K.face_on(m, (a * 7.1, y, -55.0), (0, 1, 0), -0.15, 0.15, -8.0, 8.0, DK, lift=0.05)
    for z in (50.0, 62.0, 74.0, 86.0):
        beam(m, (-hx + 0.6, y + 0.35, z), (hx - 0.6, y + 0.35, z), CA, 0.12)
        for s in (-1, 1):
            box(m, s * (hx - 0.6) - 0.3, s * (hx - 0.6) + 0.3, y, y + 0.7, z - 0.4, z + 0.4, FS, bottom=False)
    # The island to starboard: a bridge on a base, its windows, a railed top and a mast with a yard.
    ix, iz = hx + 1.0, -30.0
    box(m, ix - 3.0, ix + 3.0, y - 1.3, y + 4.0, iz - 11.0, iz + 11.0, FP, top=True, bottom=True)
    box(m, ix - 2.6, ix + 2.6, y + 4.0, y + 8.0, iz - 8.0, iz + 6.0, FP, top=True)
    for s in (-1, 1):
        K.face_on(m, (ix + s * 2.6, y + 5.6, iz - 1.0), (s, 0, 0), -6.4, 6.4, 0, 1.5, GL, lift=0.04)
    for zz, s in ((iz - 8.0, -1), (iz + 6.0, 1)):
        K.face_on(m, (ix, y + 5.6, zz), (0, 0, s), -2.2, 2.2, 0, 1.5, GL, lift=0.04)
    for a, b in (((ix - 2.6, iz - 8.0), (ix + 2.6, iz - 8.0)), ((ix + 2.6, iz - 8.0), (ix + 2.6, iz + 6.0)), ((ix + 2.6, iz + 6.0), (ix - 2.6, iz + 6.0)), ((ix - 2.6, iz + 6.0), (ix - 2.6, iz - 8.0))):
        rail(m, (a[0], y + 8.0, a[1]), (b[0], y + 8.0, b[1]), FS)
    beam(m, (ix, y + 8.0, iz), (ix, y + 20.0, iz), FS, 0.4)
    beam(m, (ix - 3.5, y + 16.5, iz), (ix + 3.5, y + 16.5, iz), FS, 0.2)
    ladder(m, (ix - 3.1, y, iz + 9.0), (ix - 3.1, y + 4.0, iz + 9.0), FS, (-1, 0, 0))
    # The deck crane forward, to port.
    cx, cz = -hx + 1.5, z0 + 15.0
    A.frustum(m, cx, cz, 1.1, 0.8, y, y + 8.0, 8, FS, top=FS)
    lattice(m, [(cx, y + 8.0, cz - 0.5), (cx, y + 8.0, cz + 0.5), (cx, y + 6.4, cz)], [(cx + 12.0, y + 10.6, cz + 8.0), (cx + 12.0, y + 10.6, cz + 8.6), (cx + 12.0, y + 10.0, cz + 8.3)], FG, 6, t=0.3, lace=0.18)
    beam(m, (cx + 12.0, y + 10.2, cz + 8.3), (cx + 12.0, y + 2.4, cz + 8.3), CA, 0.1)
    return m


# ---- the logo panels: UV 0..1 across the square, v up

def logo_flank(side, half=17.0, phi=math.radians(30.0), n=12):
    m = Mesh()
    rho = 50.0
    for i in range(n):
        for j in range(n):
            q, uv = [], []
            for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                u, v = a / n, b / n
                z = -(u - 0.5) * 2 * half * side      # read left to right from outside on either flank
                th = phi + (v - 0.5) * 2 * half / rho
                p = hull(th, z, off=0.5)   # clear of the hull at a kilometre's depth precision
                q.append(V((p[0] * side, p[1], z)))
                uv.append((u, v))
            m.face(q, uv, 0, V((side, 0.4, 0.0)))
    return m


def logo_fin(side, kind, half=9.0):
    """A square over the flat of a fin's section: the cross tail's upper fin, or the H tail's end plate."""
    x, y, z = (1.9, 33.0, 293.4) if kind == "cross" else (FIN_SPAN + 1.5, 0.0, 290.0)
    half = 8.0 if kind == "cross" else half       # inside the flat every cross tail shares
    m = Mesh()
    q, uv = [], []
    for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
        q.append(V((side * x, y + (v - 0.5) * 2 * half, z - (u - 0.5) * 2 * half * side)))
        uv.append((u, v))
    m.face(q, uv, 0, V((side, 0.0, 0.0)))
    return m


# ---- stand-ins, collision, debris

def stand_in(sides, rings):
    m = Mesh()
    zs = [float(z) for z in np.linspace(-L, L, rings + 1)]
    for za, zb in zip(zs, zs[1:]):
        skin(m, ring(za, n=sides, sag=0), ring(zb, n=sides, sag=0), CV)
    box(m, -GAL["x"], GAL["x"], GAL["y0"], GAL["y1"], GAL["z0"] - 12.0, GAL["z1"] + 12.0, PL, top=False, bottom=True)
    box(m, -HOLD["x"], HOLD["x"], HOLD["y0"], HOLD["y1"], HOLD["z0"], HOLD["z1"], ST, top=False, bottom=True)
    box(m, -CAR["x"], CAR["x"], CAR["y0"], CAR["y1"], CAR["z0"] + 6.0, CAR["z1"] - 3.0, PL, top=False, bottom=True)
    return m


def mid():
    m = stand_in(24, 20)
    for side in (-1, 1):
        for n in range(4):
            x, y, z = engine_at(side, n)
            box(m, x - 3.4, x + 3.4, y - 3.4, y + 3.4, z - ENG_HALF, z + ENG_HALF, ST, top=True, bottom=True)
            k = prof(z)
            beam(m, (side * RX * k * 0.86, -RY * k * 0.5, z), (x - side * 3.0, y, z), ST, 1.2)
    return m


def mid_deck():
    m = Mesh()
    box(m, -DECK_X, DECK_X, DECK_Y - 1.4, DECK_Y, DECK_Z0, DECK_Z1, DE, top=True, bottom=True)
    box(m, DECK_X - 2.0, DECK_X + 4.0, DECK_Y, DECK_Y + 8.0, -41.0, -19.0, PL, top=True)
    return m


def collisions():
    """The body's convex hulls: a hull per envelope section, the fins, the gallery, the hold and the car."""
    out = []
    for si in range(5):
        c = Mesh()
        zs = [SECT[si], (SECT[si] + SECT[si + 1]) / 2, SECT[si + 1]]
        rings = [ring(z, n=12, sag=0) for z in zs]
        for a, b in zip(rings, rings[1:]):
            skin(c, a, b, 0)
        poly(c, rings[0], 0, (0, 0, -1))
        poly(c, rings[-1], 0, (0, 0, 1))
        out.append(c)
    out.append(K.col_box(-GAL["x"], GAL["x"], GAL["y0"], GAL["y1"], GAL["z0"] - 24.0, GAL["z1"] + 24.0))
    out.append(K.col_box(-HOLD["x"], HOLD["x"], HOLD["y0"], HOLD["y1"], HOLD["z0"], HOLD["z1"]))
    out.append(K.col_box(-CAR["x"], CAR["x"], CAR["y0"], CAR["y1"], CAR["z0"], CAR["z1"]))
    return out


def part_collisions():
    c = {}
    for side in (-1, 1):
        for n in range(4):
            x, y, z = engine_at(side, n)
            c["col_" + engine_name(side, n)] = K.col_box(x - 4.4, x + 4.4, y - 6.4, y + 5.0, z - ENG_HALF - 1.6, z + ENG_HALF + 2.0)
    for i, (p, up) in enumerate(turret_seats()):
        y0, y1 = sorted((p[1], p[1] + up * 4.4))
        c["col_turret%d" % i] = K.col_box(p[0] - 3.4, p[0] + 3.4, y0, y1, p[2] - 3.4, p[2] + 3.4)
    c["col_crane_side"] = K.col_box(GAL["x"], HOOK_SIDE[0] + 1.5, -58.0, -50.0, HOOK_SIDE[2] - 2.0, HOOK_SIDE[2] + 2.0)
    c["col_crane_trapeze"] = K.col_box(-9.6, 9.6, HOLD["y0"] - 9.4, HOLD["y0"], HOOK_TRAPEZE[2] - 8.0, HOOK_TRAPEZE[2] + 8.0)
    c["col_crane_stern"] = K.col_box(-3.0, 3.0, -4.0, 8.5, 300.0, 379.0)
    c["col_deck"] = K.col_box(-DECK_X - 3.0, DECK_X + 3.0, DECK_Y - 1.5, DECK_Y, DECK_Z0, DECK_Z1 + 9.0)
    for name in list(TAILS) + ["fins_h"]:
        for i, spec in enumerate(fin_specs(name)):
            c["col_%s%d" % (name, i)] = Mesh()
            fin(c["col_%s%d" % (name, i)], spec, 0, coarse=True)
    c["col_deck_island"] = K.col_box(DECK_X - 2.0, DECK_X + 4.0, DECK_Y, DECK_Y + 8.0, -41.0, -19.0)
    return c


def debris():
    """What a falling hull sheds: lengths of ring girder, a longitudinal, torn canvas. Each about its own middle."""
    rng = seeded("debris")
    out = []
    for i in range(4):
        d = Mesh()
        a0 = rng.uniform(0, 2 * math.pi)
        n = int(rng.integers(4, 8))
        pts_o = [V((48.0 * math.cos(a0 + 0.17 * k), 48.0 * math.sin(a0 + 0.17 * k), 0.0)) for k in range(n + 1)]
        pts_i = [p * 0.94 for p in pts_o]
        c = sum(pts_o) / len(pts_o)
        for k in range(n):
            q = [pts_o[k] - c, pts_o[k + 1] - c, pts_i[k + 1] - c, pts_i[k] - c]
            poly(d, q, GI if rng.uniform() < 0.5 else CH, (0, 0, 1))
            poly(d, q, CH, (0, 0, -1))
        out.append(d)
    for i in range(2):
        d = Mesh()
        lattice(d, [(-12.0, 0.6, 0), (-12.0, -0.6, 0.5), (-12.0, -0.6, -0.5)], [(12.0, 0.6, 0), (12.0, -0.6, 0.5), (12.0, -0.6, -0.5)], FG, 8, t=0.35, lace=0.2)
        out.append(A.charred(d, rng, 0.5))
    for i in range(3):
        d = Mesh()
        w, h = rng.uniform(8, 16), rng.uniform(6, 12)
        q = [(-w / 2, 0, -h / 2), (w / 2, rng.uniform(-1, 1), -h / 2), (w / 2 * rng.uniform(0.5, 1), rng.uniform(-1.5, 1.5), h / 2), (-w / 2, 0, h / 2 * rng.uniform(0.4, 1))]
        poly(d, q, CV, (0, 1, 0))
        poly(d, q, CH, (0, -1, 0))
        out.append(d)
    return out


# ---- the paint layouts: how much of a canvas texel takes each of the owner's three colours

def _layout_nation(z, a, th, fin):
    c2 = ((z >= -100) & (z < -34)) | ((z >= 34) & (z < 100))
    c3 = ((z >= -34) & (z < 34)) | (z < -290) | fin
    return np.where(c3, 3, np.where(c2, 2, 1))


def _layout_corporation(z, a, th, fin):
    panel = (z >= -75) & (z < 75) & (a > 12) & (a < 58)
    c2 = ((np.abs(a) < 10) & (z > -300) & (z < 260)) | (a < -55) | fin
    return np.where(panel & ~fin, 3, np.where(c2, 2, 1))


def _layout_security(z, a, th, fin):
    c1 = (z < -238) | (z > 296) | fin
    c2 = ((z >= -238) & (z < -224)) | ((z > 282) & (z <= 296))
    c3 = (z >= -224) & (z < -218)
    return np.where(c1, 1, np.where(c2, 2, np.where(c3, 3, 0)))


def _layout_pirate(z, a, th, fin):
    i = np.floor((th % (2 * math.pi)) / (2 * math.pi / 32))
    j = np.floor((z + 333.0) / 10.8)
    ii = np.where(i < 16, i, 31 - i)
    zig = np.abs(((j + 2 * ii) % 12) - 6)
    band = np.floor((j + zig) / 7)
    slot = np.where(((band * 7 + np.floor(ii / 4)) % 5) != 0, band % 3, (band + 2) % 3)
    return np.where(fin, 3, slot + 1)


LAYOUTS = {"nation": _layout_nation, "corporation": _layout_corporation, "security": _layout_security, "pirate": _layout_pirate}


def emit_material(name, mode):
    """A bake material whose emission is the object-space position over 1000 plus a half (position), or colour."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    em = nt.nodes.new("ShaderNodeEmission")
    out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
    if mode == "position":
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        mapping = nt.nodes.new("ShaderNodeVectorMath")
        mapping.operation = "MULTIPLY_ADD"
        mapping.inputs[1].default_value = (0.001, 0.001, 0.001)
        mapping.inputs[2].default_value = (0.5, 0.5, 0.5)
        nt.links.new(geo.outputs["Position"], mapping.inputs[0])
        nt.links.new(mapping.outputs["Vector"], em.inputs["Color"])
    else:
        em.inputs["Color"].default_value = (*mode, 1.0)
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    nt.nodes.remove(bsdf)
    return mat


def prof_np(z):
    t = (z + L) / (2 * L)
    bow = np.sqrt(np.clip(1 - ((0.18 - t) / 0.18) ** 2, 0.0, 1.0))
    stern = 1 - 0.93 * (np.clip(t - 0.55, 0.0, None) / 0.45) ** 1.8
    return np.where(t < 0.18, bow, np.where(t < 0.55, 1.0, stern))


def bake_masks(B, objs, canvas_faces, out_dir, everything, size=2048):
    """Bakes each atlas texel's position and whether it is canvas (canvas_faces: per object, per polygon), then
    writes the four layouts' masks from them."""
    atlas_mat = objs[0].data.materials[0]
    pos_mat = emit_material("mask_position", "position")
    kind_mats = [emit_material("mask_other", (0.0, 0.0, 0.0)), emit_material("mask_canvas", (1.0, 0.0, 0.0))]
    imgs = {k: bpy.data.images.new("mask_" + k, size, size, alpha=True, float_buffer=True) for k in ("position", "kind")}
    for img in imgs.values():
        img.colorspace_settings.name = "Non-Color"
    scene = bpy.context.scene
    keep = scene.cycles.samples
    scene.cycles.samples = 1
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(pos_mat)
    B._bake([objs], everything, imgs["position"], "EMIT")
    for o in objs:
        o.data.materials.clear()
        for mat in kind_mats:
            o.data.materials.append(mat)
        flags = canvas_faces[o.name]
        if len(flags) != len(o.data.polygons):
            raise SystemExit("%s: %d faces built, %d in the mesh" % (o.name, len(flags), len(o.data.polygons)))
        o.data.polygons.foreach_set("material_index", [1 if f else 0 for f in flags])
    B._bake([objs], everything, imgs["kind"], "EMIT")
    scene.cycles.samples = keep
    for o in everything:
        o.hide_render = False
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(atlas_mat)
        o.data.polygons.foreach_set("material_index", [0] * len(o.data.polygons))
    pos = (B._pixels(imgs["position"])[:, :, :3] - 0.5) * 1000.0
    kind = B._pixels(imgs["kind"])
    covered = kind[:, :, 3] > 0.5
    painted = kind[:, :, 0] > 0.5
    # Blender's (X, Y, Z) is the gamez (X, -Z, Y).
    x, y, z = pos[:, :, 0], pos[:, :, 2], -pos[:, :, 1]
    # A fin stands clear of the envelope's own radius, aft.
    fin = painted & (z > 200.0) & (np.sqrt((x / RX) ** 2 + (y / RY) ** 2) > prof_np(z) * 1.04 + 0.02)
    a = np.degrees(np.arctan2(y, np.abs(x)))
    th = np.arctan2(y, x)
    # A ragged edge: the boundaries wander a metre or so with the position.
    zz = z + 1.2 * np.sin(x * 0.37 + y * 0.53) + 0.8 * np.sin(y * 0.91 + z * 0.11)
    aa = a + 0.9 * np.sin(z * 0.23) + 0.6 * np.sin(z * 0.71 + x * 0.3)
    for name, fn in LAYOUTS.items():
        slot = np.where(painted, fn(zz, aa, th, fin), 0)
        rgb = np.stack([(slot == k).astype(np.float32) for k in (1, 2, 3)], axis=2)
        rgb = B._dilate(rgb, covered, steps=6)
        B._write_jpeg(os.path.join(out_dir, "%s_mask_%s.jpg.bin" % (NAME, name)), rgb, 90)
    for img in imgs.values():
        bpy.data.images.remove(img)


def bake_plate_mask(B, objs, plate_faces, out_path, everything, size=2048):
    """Bakes which texels of the fittings' atlas are painted plate into the mask's blue channel: the run-time paint
    tints them with the owner's third colour (plate_faces: per object, per polygon)."""
    atlas_mat = objs[0].data.materials[0]
    mats = [emit_material("plate_other", (0.0, 0.0, 0.0)), emit_material("plate_painted", (0.0, 0.0, 1.0))]
    img = bpy.data.images.new("mask_plate", size, size, alpha=True, float_buffer=True)
    img.colorspace_settings.name = "Non-Color"
    scene = bpy.context.scene
    keep = scene.cycles.samples
    scene.cycles.samples = 1
    for o in objs:
        o.data.materials.clear()
        for mat in mats:
            o.data.materials.append(mat)
        flags = plate_faces[o.name]
        if len(flags) != len(o.data.polygons):
            raise SystemExit("%s: %d faces built, %d in the mesh" % (o.name, len(flags), len(o.data.polygons)))
        o.data.polygons.foreach_set("material_index", [1 if f else 0 for f in flags])
    B._bake([objs], everything, img, "EMIT")
    scene.cycles.samples = keep
    for o in everything:
        o.hide_render = False
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(atlas_mat)
        o.data.polygons.foreach_set("material_index", [0] * len(o.data.polygons))
    kind = B._pixels(img)
    rgb = np.stack([np.zeros_like(kind[:, :, 2]), np.zeros_like(kind[:, :, 2]), (kind[:, :, 2] > 0.5).astype(np.float32)], axis=2)
    B._write_jpeg(out_path, B._dilate(rgb, kind[:, :, 3] > 0.5, steps=6), 90)
    bpy.data.images.remove(img)


# ---- the file

def look(albedo, ao, grime, relief):
    """The baked colour: occlusion, the photo's relief lit from above, and soot on the lower hull."""
    shade = 0.42 + 0.58 * ao
    lift = np.clip(1.0 + 0.5 * relief, 0.75, 1.25)
    dust = 0.16 * np.clip(grime, 0.0, 1.0)
    col = albedo * (shade * lift)[:, :, None]
    return col * (1 - dust[:, :, None]) + np.array((0.03, 0.03, 0.028)) * dust[:, :, None]


def photos(folder):
    import model_bake as B
    out, by = [], {}
    for stem, asset, tile, tint, paint, cover in MATS:
        if isinstance(asset, tuple):
            under_ = by[asset[0]]
            colour = A.lettering(under_.colour, asset[1])
            normal = None if under_.normal is None else under_.normal[:colour.shape[0], :colour.shape[1]]
            out.append(B.Photo(stem, colour, normal, tile))
        elif asset is None:
            out.append(B.Photo(stem, np.ones((8, 8, 3)) * np.array(tint), None, tile))
        elif asset == "GEN:rings":
            out.append(B.Photo(stem, F.rings(), None, tile))
        elif asset == "GEN:stack":
            out.append(B.Photo(stem, F.stack(), None, tile))
        else:
            base = os.path.join(folder, asset)
            colour = B.repaint(B.load_photo(os.path.join(base, "diff_1k.jpg")), tint, paint, cover)
            if stem in CALM:
                # Doped canvas is even: the photo's stains are drawn most of the way back to its mean.
                colour = colour + (colour.mean(axis=(0, 1)) - colour) * CALM[stem]
            out.append(B.Photo(stem, colour, B.load_photo(os.path.join(base, "nor_gl_1k.jpg")), tile))
        by[stem] = out[-1]
    return out


def weld(o):
    """Joins an object's faces where their corners meet, so the atlas lays a box's side down as one island. Left
    as built when that would drop a face (two faces back to back on the same corners)."""
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(o.data)
    count = len(bm.faces)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-4)
    if len(bm.faces) == count:
        bm.to_mesh(o.data)
    bm.free()


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.join(HERE, "models"))
    p.add_argument("--render", help="folder for the review cells (a cargo_hull/ folder is made in it)")
    p.add_argument("--data-root", default=os.environ.get("CSVM_DATA_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(HERE))))
    p.add_argument("--photos", help="the Poly Haven downloads (MATERIALS.md); default <data-root>/.scratchKeep/appalachia-brief/e11/polyhaven")
    p.add_argument("--hull-size", type=int, default=4096, help="the hull atlas's side in texels")
    p.add_argument("--fit-size", type=int, default=2048, help="the fittings atlas's side in texels")
    p.add_argument("--chapter")
    return p.parse_args(argv)


def build():
    """Every mesh of the file by node name, in two atlas sets, and the marks (empties)."""
    near = Mesh()
    gallery(near)
    hold(near)
    control_car(near)
    for i in range(4):
        turret_seat(near, i)
    hull_set = {"near0": near, "fins_h": fins("fins_h"), "mid": mid(), "far": stand_in(12, 10)}
    hull_set.update({name: fins(name) for name in TAILS})
    for si in range(5):
        hull_set["envelope%d" % si] = envelope(si)
        hull_set["frame%d" % si] = frame(si)
    fit, marks = {}, {}
    for side in (-1, 1):
        for n in range(4):
            name = engine_name(side, n)
            fit[name], fit[name + "_prop"], fit[name + "_wreck"] = nacelle(side, n), propeller(side, n), nacelle_wreck(side, n)
            marks[name + "_hub"] = tuple(engine_at(side, n) + V((0.0, 0.0, ENG_HALF + 0.6)))
    for i in range(4):
        fit["turret%d" % i], fit["gun%d" % i] = turret_cupola(i), turret_guns(i)
        fit["turret%d_wreck" % i] = turret_wreck(i)
        marks.update(turret_rig(i))
    fit.update(crane_side=crane_side(), crane_trapeze=crane_trapeze(), crane_stern=crane_stern(), deck=deck(), mid_deck=mid_deck())
    for i, d in enumerate(debris()):
        fit["debris%d" % i] = d
    marks.update(hookpoint_side=HOOK_SIDE, hookpoint_trapeze=HOOK_TRAPEZE, hookpoint_stern=HOOK_STERN, deckpoint=DECKPOINT)
    logos = {"logo_r": logo_flank(1), "logo_l": logo_flank(-1), "logo_fin_r": logo_fin(1, "cross"), "logo_fin_l": logo_fin(-1, "cross"),
             "logo_finh_r": logo_fin(1, "h"), "logo_finh_l": logo_fin(-1, "h")}
    cols = {"collision%d" % i: c for i, c in enumerate(collisions())}
    cols.update(part_collisions())
    return hull_set, fit, logos, cols, marks


def main():
    import model_bake as B
    K.configure([t for _, _, t, *_ in MATS], CH)
    args = parse_args()
    folder = args.photos or os.path.join(args.data_root, ".scratchKeep", "appalachia-brief", "e11", "polyhaven")
    if not os.path.isdir(folder):
        raise SystemExit("no Poly Haven downloads at %s (MATERIALS.md says how to fetch them)" % folder)
    vb.reset_scene()
    os.makedirs(args.out, exist_ok=True)
    mats = [B.material(p) for p in photos(folder)]
    for mat in mats:
        # The bake's grime is a building's splash band; a ship takes soot that deepens from the waist to the keel.
        for node in mat.node_tree.nodes:
            if node.type == "MAP_RANGE":
                node.inputs["From Min"].default_value = 30.0
                node.inputs["From Max"].default_value = -90.0
    col_mat = bpy.data.materials.new("collision")
    logo_mat = bpy.data.materials.new("logo")
    # Occlusion reaches a ship's distances, and the ground the bake stands a building on is taken out from under it.
    B.setup(samples=24, ao_distance=30.0)
    bpy.data.objects["bake_ground"].location = (0.0, 0.0, -20000.0)

    hull_set, fit, logos, cols, marks = build()
    obj = {}
    for name, mesh in list(hull_set.items()) + list(fit.items()):
        obj[name] = cb.to_object(name, mesh, 0, mats)
        B.flip_uv0(obj[name])
    for name, mesh in logos.items():
        obj[name] = cb.to_object(name, mesh, 0, logo_mat)
        obj[name].data.uv_layers.remove(obj[name].data.uv_layers["UV1"])
    for name, mesh in cols.items():
        obj[name] = cb.to_object(name, mesh, 0, col_mat)
    everything = list(bpy.context.scene.objects)

    envelopes = [obj["envelope%d" % i] for i in range(5)]
    tails = [obj[n] for n in TAILS if n != "fins"]
    for o in envelopes + [obj["fins"], obj["fins_h"]] + tails:
        weld(o)
        o.data.polygons.foreach_set("use_smooth", [True] * len(o.data.polygons))
        o.data.set_sharp_from_angle(angle=math.radians(40.0))
    weld(obj["near0"])
    frames = [obj["frame%d" % i] for i in range(5)]
    stand = [obj["mid"], obj["far"]]
    solid = [obj["near0"], obj["fins"]] + envelopes
    # The frame shows only through a burnt section, so it takes a stand-in's share of the atlas and leaves the canvas the rest.
    B.bake(NAME, [solid, [obj["fins_h"]]] + [[t] for t in tails] + [frames, [obj["mid"]], [obj["far"]]], args.hull_size, args.out, everything, look, shrink=stand + frames)
    canvas_faces = {n: [k in (CV, TP) for _, _, k in hull_set[n].faces] for n in hull_set}
    bake_masks(B, solid + [obj["fins_h"]] + tails + stand, canvas_faces, args.out, everything)
    live = [obj[n] for n in fit if not n.endswith("_wreck") and not n.startswith("debris") and n != "mid_deck"]
    wrecks = [obj[n] for n in fit if n.endswith("_wreck")]
    loose = [obj[n] for n in fit if n.startswith("debris")]
    B.bake(NAME + "_fit", [live, wrecks, loose, [obj["mid_deck"]]], args.fit_size, args.out, everything, look, shrink=[obj["mid_deck"]])
    bake_plate_mask(B, live, {n: [k == FP for _, _, k in fit[n].faces] for n in fit}, os.path.join(args.out, NAME + "_fit_mask.jpg.bin"), everything)

    objs = list(obj.values())
    for name, (x, y, z) in marks.items():
        mark = bpy.data.objects.new(name, None)
        mark.location = (x, -z, y)
        bpy.context.scene.collection.objects.link(mark)
        objs.append(mark)
    path = cb.export(objs, args.out, "", NAME, image_format="NONE")
    count = {n: m.triangles() for n, m in list(hull_set.items()) + list(fit.items())}
    group = lambda pre: sum(v for k, v in count.items() if k.startswith(pre))
    engines = sum(v for k, v in count.items() if k[1:4] == "eng" and not k.endswith("_wreck"))
    print("CARGO_HULL %s: near0 %d, fins %d, envelope %d, frame %d, engines %d (wrecks %d), turrets %d, crane_side %d, crane_trapeze %d, "
          "crane_stern %d, deck %d, mid %d, mid_deck %d, far %d, debris %d, collision %d hull(s); %s (%d bytes)" % (
              NAME, count["near0"], count["fins"], group("envelope"), group("frame"), engines,
              sum(v for k, v in count.items() if k.endswith("_wreck")), group("turret") + group("gun"), count["crane_side"],
              count["crane_trapeze"], count["crane_stern"], count["deck"], count["mid"], count["mid_deck"], count["far"], group("debris"),
              len(cols), path, os.path.getsize(path)))
    print("CARGO_HULL marks %s" % json.dumps({k: [round(float(c), 3) for c in v] for k, v in marks.items()}, sort_keys=True))
    if args.render:
        render(obj, os.path.join(args.render, NAME), args.out)


# The review cells' owners: a layout each, in the three colours their paint data resolves to (sRGB).
REVIEW = [("nation", ((179, 35, 54), (255, 255, 255), (60, 59, 110))), ("corporation", ((243, 194, 0), (25, 25, 25), (255, 255, 255))),
          ("security", ((52, 38, 107), (243, 194, 0), (23, 23, 21))), ("pirate", ((177, 130, 66), (119, 74, 43), (66, 39, 15)))]


def render(obj, out, model_dir):
    """Review cells under a sun: the bare hull from four sides, each fitting close, and each layout tinted as the
    game will, the mask's three channels choosing the owner's colours over the canvas."""
    os.makedirs(out, exist_ok=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    bpy.data.objects["bake_ground"].hide_render = True
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    scene.render.image_settings.file_format = "PNG"
    world = scene.world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.35, 0.52, 0.80, 1.0)
    bg.inputs[1].default_value = 1.0
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 4.0
    sun.rotation_euler = (math.radians(52), 0.0, math.radians(140))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.clip_end = 8000.0
    cam.data.lens = 60.0
    scene.collection.objects.link(cam)
    scene.camera = cam
    hidden = ("mid", "far", "mid_deck")

    def show(names):
        for n, o in obj.items():
            o.hide_render = not (n in names) or n.startswith(("collision", "col_")) or n in hidden

    def aim(target, direction, dist):
        # target and direction in the gamez frame; Blender's is (x, -z, y).
        t = np.array((target[0], -target[2], target[1]))
        d = np.array((direction[0], -direction[2], direction[1]), dtype=float)
        d /= np.linalg.norm(d)
        eye = t + d * dist
        cam.location = tuple(eye)
        import mathutils
        cam.rotation_euler = mathutils.Vector(tuple(-d)).to_track_quat("-Z", "Y").to_euler()

    def shot(name):
        scene.render.filepath = os.path.join(out, name + ".png")
        bpy.ops.render.render(write_still=True)

    body = ["near0", "fins"] + ["envelope%d" % i for i in range(5)] + [n for n in obj if n[1:4] == "eng" and not n.endswith("_wreck")]
    body += ["turret%d" % i for i in range(4)] + ["gun%d" % i for i in range(4)]
    every = body + ["crane_side", "crane_trapeze", "crane_stern"]
    decked = [n for n in every if n != "fins"] + ["fins_h", "deck", "logo_finh_r", "logo_finh_l"]
    show(every)
    for name, d, dist in (("hull__starboard", (1, 0.12, 0), 1100), ("hull__bow_quarter", (0.8, 0.3, -1), 1000), ("hull__stern_below", (0.7, -0.35, 1), 1000), ("hull__above", (0.25, 1, 0.5), 1000)):
        aim((0, -10, 0), d, dist)
        shot(name)
    for name, target, d, dist in (("fit__crane_side", (50, -58, 46), (0.7, -0.15, 1), 150), ("fit__crane_trapeze", (0, -84, 0), (0.6, -0.45, 1), 90),
                                  ("fit__crane_stern", (0, -8, 345), (1, 0.25, 0.6), 130),
                                  ("fit__engine", tuple(engine_at(1, 1)), (1, 0.2, 0.9), 60), ("fit__gallery", (13, -55, -60), (1, -0.1, 0.5), 110),
                                  ("fit__hold", (0, -72, 0), (1, -0.25, -0.8), 130), ("fit__car", (0, -50, -262), (1, -0.1, -0.9), 90)):
        aim(target, d, dist)
        shot(name)
    show(decked)
    for name, target, d, dist in (("fit__deck", (0, 52, 10), (0.6, 0.5, 1), 260), ("hull__h_tail", (0, 10, 150), (0.6, 0.35, 1), 520)):
        aim(target, d, dist)
        shot(name)
    for tail in TAILS:
        show([n for n in every if n != "fins"] + [tail, "logo_fin_r"])
        aim((0, 0, 285), (1, 0.08, 0.25), 300)
        shot("hull__tail_" + tail)
    # A burnt section: the middle one's canvas off, its frame showing.
    show([n for n in every if n != "envelope2"] + ["frame2"])
    aim((0, 0, 0), (1, 0.2, 0.35), 520)
    shot("hull__section_burnt")
    show(every + ["logo_r", "logo_l", "logo_fin_r", "logo_fin_l"])
    mat = obj["envelope0"].data.materials[0]
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
    logo = obj["logo_r"].data.materials[0]
    logo.use_nodes = True
    next(n for n in logo.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.85, 0.85, 0.82, 1.0)
    lin = lambda c: tuple((v / 255.0 / 12.92) if v / 255.0 <= 0.04045 else ((v / 255.0 + 0.055) / 1.055) ** 2.4 for v in c)
    for layout, colours in REVIEW:
        mask = nt.nodes.new("ShaderNodeTexImage")
        mask.image = bpy.data.images.load(os.path.join(model_dir, "%s_mask_%s.jpg.bin" % (NAME, layout)))
        mask.image.colorspace_settings.name = "Non-Color"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(mask.outputs["Color"], sep.inputs["Color"])
        # The canvas keeps its shading: each colour is scaled by the atlas's value over the bare canvas's.
        prev = tex.outputs["Color"]
        for ch, c in zip(("Red", "Green", "Blue"), colours):
            paint = nt.nodes.new("ShaderNodeMix")
            paint.data_type = "RGBA"
            paint.blend_type = "MULTIPLY"
            paint.inputs["Factor"].default_value = 1.0
            paint.inputs["A"].default_value = (*[v * 1.9 for v in lin(c)], 1.0)
            nt.links.new(tex.outputs["Color"], paint.inputs["B"])
            mix = nt.nodes.new("ShaderNodeMix")
            mix.data_type = "RGBA"
            nt.links.new(sep.outputs[ch], mix.inputs["Factor"])
            nt.links.new(prev, mix.inputs["A"])
            nt.links.new(paint.outputs["Result"], mix.inputs["B"])
            prev = mix.outputs["Result"]
        nt.links.new(prev, bsdf.inputs["Base Color"])
        aim((0, -10, 0), (0.85, 0.25, 0.55), 1000)
        shot("paint__" + layout)
        aim((0, 10, 240), (1, 0.2, 0.9), 330)
        shot("paint__%s_stern" % layout)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])


if __name__ == "__main__":
    main()
