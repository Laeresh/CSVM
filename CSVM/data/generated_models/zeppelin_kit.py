"""The blocks every generated zeppelin is built from: cargo_hull.py's own hull and zeppelin.py's classes.

A hull is an envelope lofted round a profile, cut into sections (one gas bag each) with the rib frame a burnt
section leaves, plus nacelles, fins, stand-ins, collision hulls, debris, logo squares and the owner-paint masks.
Everything is drawn in the gamez frame: metres, Y up, the bow toward -Z, starboard +X, the origin at the
envelope's middle. A script calls nothing here before importing it; the material table is configured on import.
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
import farms as F  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import V, Mesh, beam, box, poly, put, rot  # noqa: E402

cb = K.cb
bpy = cb.bpy
vb = cb.vb
UP = np.array((0.0, 1.0, 0.0))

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


def seeded(stem, name):
    return np.random.default_rng(zlib.crc32((stem + ":" + name).encode()))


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


# ---- the envelope

class Hull:
    """An envelope of half-length L, half-beam RX and half-height RY round prof(z), the radius at z as a share
    of the greatest. sect holds the sections' ends, bow first; each section is lofted through rings + 1 rings
    (rings is one count, or one per section), a main frame and its tape on every sixth of them."""

    def __init__(self, L, RX, RY, sect, prof, sides=36, rings=12):
        self.L, self.RX, self.RY, self.sect, self.prof, self.sides, self.rings = L, RX, RY, sect, prof, sides, rings

    def hull(self, th, z, s=1.0, off=0.0):
        k = self.prof(z) * s
        return V(((self.RX * k + off) * math.cos(th), (self.RY * k + off) * math.sin(th), z))

    def under(self, x, z):
        """The envelope's underside over (x, z)."""
        k = self.prof(z)
        return -self.RY * k * math.sqrt(max(0.0, 1 - (x / (self.RX * k)) ** 2))

    def ring(self, z, n=None, sag=True, s=1.0):
        """A ring's points: each stringer and, with sag, the point halfway to the next, all on the hull's ellipse."""
        n = n or self.sides
        pts, half = [], math.pi / n
        for i in range(n):
            th = 2 * math.pi * i / n + half
            pts.append(self.hull(th, z, s))
            if sag:
                pts.append(self.hull(th + half, z, s))
        return pts

    def skin(self, m, a, b, k, flip=False):
        """The band between two rings. Its UV runs round the hull and along it in metres over the material's tile,
        so the photo crosses the facets unbroken; a planar map a facet would turn the envelope into a patchwork."""
        RX, RY = self.RX, self.RY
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

    def section_rings(self, si):
        return self.rings if isinstance(self.rings, int) else self.rings[si]

    def section_z(self, si):
        return [float(z) for z in np.linspace(self.sect[si], self.sect[si + 1], self.section_rings(si) + 1)]

    def envelope(self, si):
        L, ring, skin, prof = self.L, self.ring, self.skin, self.prof
        m = Mesh()
        zs = self.section_z(si)
        for za, zb in zip(zs, zs[1:]):
            skin(m, ring(za), ring(zb), CV)
        if si == len(self.sect) - 2 and prof(L) > 0:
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
        for z in zs[0::self.section_rings(si) // 6]:
            if prof(z) > 0.12 and (si == 0 or z > zs[0]):
                skin(m, ring(z - 0.6, s=1.003), ring(z + 0.6, s=1.003), TP)
        return m

    def frame(self, si):
        """The section's ribs: a ring girder at each main frame and twelve longitudinals between them."""
        ring, skin, prof, hull, SIDES = self.ring, self.skin, self.prof, self.hull, self.sides
        m = Mesh()
        zs = self.section_z(si)
        main = [z for z in zs[0::self.section_rings(si) // 6] if prof(z) > 0.1]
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
            ya, yb = -self.RY * prof(za) * 0.93, -self.RY * prof(zb) * 0.93
            lattice(m, [(0, ya + 3.0, za), (2.0, ya, za), (-2.0, ya, za)], [(0, yb + 3.0, zb), (2.0, yb, zb), (-2.0, yb, zb)], GI, 2, t=0.4, lace=0.25)
        return m

    def stand_in(self, m, sides, rings):
        """The envelope alone in sides stringers and rings bands, for a stand-in."""
        zs = [float(z) for z in np.linspace(-self.L, self.L, rings + 1)]
        for za, zb in zip(zs, zs[1:]):
            self.skin(m, self.ring(za, n=sides, sag=0), self.ring(zb, n=sides, sag=0), CV)
        return m

    def section_hulls(self):
        """A convex hull per section."""
        out = []
        for si in range(len(self.sect) - 1):
            c = Mesh()
            zs = [self.sect[si], (self.sect[si] + self.sect[si + 1]) / 2, self.sect[si + 1]]
            rings = [self.ring(z, n=12, sag=0) for z in zs]
            for a, b in zip(rings, rings[1:]):
                self.skin(c, a, b, 0)
            poly(c, rings[0], 0, (0, 0, -1))
            poly(c, rings[-1], 0, (0, 0, 1))
            out.append(c)
        return out


# ---- the fins

SECTION = [(0.0, 0.0), (0.08, 0.7), (0.25, 1.0), (0.6, 1.0), (0.85, 0.55), (1.0, 0.0)]


def fin(m, spec, k, coarse=False, sec=SECTION, hinge=0.0):
    """One fin lofted through its stations on a symmetric section, flat over its middle, closed at both ends.
    spec is (origin, span axis, thickness axis, stations), a station (span, leading z, trailing z, thickness).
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


# The fin forms are drawn for the cargo zeppelin's hull (half-length 333, half-height 49); sz scales their z and
# sr their span to another hull. Each is 1.0 at the kit's own size, which leaves the cargo zeppelin's fins exact.
FIN = 0.75          # the H tail at three quarters of its first size, about the stern
FIN_SPAN = 86.0 * FIN
TIP = 48.0          # a cross tail's fins stop under the envelope's greatest radius, RY
RUDDER = 14.0       # the rudder's chord, drawn as a dark hinge line
SLAB = [(0.0, 0.0), (0.04, 0.7), (0.12, 1.0), (0.8, 1.0), (0.93, 0.55), (1.0, 0.0)]
# The cross tails: a fin's (leading z, trailing z) at the share f of its span, e = sqrt(1 - f * f).
TAILS = {
    "fins": lambda f, e: (312.0 - 62.0 * e, 322.0 - 6.0 * (1 - e)),        # rounded
    "fins_flat": lambda f, e: (210.0 + 75.0 * f, 320.0),                   # a long raked edge under a flat top
    "fins_steep": lambda f, e: (245.0 + 40.0 * f, 322.0),                  # short and upright
    "fins_long": lambda f, e: (195.0 + 75.0 * f, 338.0),                   # its rudder past the stern
    "fins_swept": lambda f, e: (215.0 + 75.0 * f, 300.0 + 28.0 * f),       # the rudder raked aft
    "fins_arc": lambda f, e: (222.0 + 55.0 * (1 - e), 320.0),              # a flat top over a rounded leading edge
    "fins_raked": lambda f, e: (236.0 + 80.0 * f, 322.0 + 30.0 * f),       # large, raked hard, its tip trailing past the stern
    "fins_low": lambda f, e: (234.0 + 10.0 * f, 304.0 + 4.0 * f),          # long and low, nearly rectangular, clear of the tail cone
    "fins_fish": lambda f, e: (270.0 + 72.0 * f ** 5, 324.0 - 8.0 * f + 26.0 * f ** 4),  # a fish tail: crescent lobes swept to tips past the stern
    "fins_tri_y": lambda f, e: tuple(float(np.interp(f, *zip(*edge))) for edge in TRI_Y),   # swept blades, the tip past the stern
}
# fins_tri_y's leading and trailing edges, each (span share, z) through the original's fin outline: a root swept steeply
# off the hull, a shallower middle, and the tip raked back past the stern. The leading edge's first point is inside the hull.
TRI_Y = (((0.0, 240.0), (0.48, 282.2), (0.6, 306.0), (0.86, 317.3), (0.92, 321.8), (0.978, 331.1), (1.0, 339.9)),
         ((0.0, 336.0), (0.176, 335.8), (0.419, 327.0), (0.844, 333.1), (1.0, 339.9)))
# A fin form's span shares where it is drawn through more stations than the cross tails' seven.
STATIONS = {"fins_tri_y": (0.05, 0.3, 0.48, 0.54, 0.6, 0.7, 0.8, 0.86, 0.92, 0.95, 0.978, 0.99, 0.998)}
SPANS = {"fins_raked": 86.0, "fins_fish": 76.0, "fins_tri_y": 102.0}   # a cross tail's span where it is not TIP
# A tail of other than four fins: its fins' directions round the hull, degrees from starboard toward the spine. fins_tri_y
# is an inverted Y, one fin under the keel and two raised 30 degrees off the waist.
ARMS = {"fins_tri_y": (-90.0, 30.0, 150.0)}
FORMS = list(TAILS) + ["fins_h"]


def fin_z(z, pivot=280.0):
    return pivot + (z - pivot) * FIN


def fin_specs(kind, sz=1.0, sr=1.0):
    """A tail's fins, each as (origin, span axis, thickness axis, stations of span, leading z, trailing z,
    thickness). A TAILS kind is four fins in a cross, or the fins ARMS gives it. "fins_h" is a tailplane each side
    with an end plate on its tip, which leaves the deck's approach over the stern clear."""
    specs = []
    if kind in TAILS:
        tip = SPANS.get(kind, TIP)
        for phi in [math.radians(a) for a in ARMS[kind]] if kind in ARMS else [math.pi / 2 * q for q in range(4)]:
            d = V((math.cos(phi), math.sin(phi), 0.0))
            st = []
            for f in STATIONS.get(kind, (0.05, 0.3, 0.55, 0.75, 0.9, 0.97, 0.995)):
                e = math.sqrt(1.0 - f * f)
                le, te = TAILS[kind](f, e)
                st.append((tip * sr * f, le * sz, te * sz, 3.0 * min(1.0, e / 0.5) if kind == "fins" else 3.0))
            specs.append((V((0.0, 0.0, 0.0)), d, V((-d[1], d[0], 0.0)), st))
        return specs
    for s in (-1, 1):
        plane = [(FIN_SPAN * sr * f, fin_z(222.0 + 40.0 * f * f) * sz, fin_z(312.0 - 6.0 * f * f) * sz, (6.0 - 3.0 * f) * FIN) for f in (0.05, 0.35, 0.65, 0.85, 1.0)]
        specs.append((V((0.0, 0.0, 0.0)), V((s, 0.0, 0.0)), V((0.0, 1.0, 0.0)), plane))
        plate = []
        for h in (-34.0, -30.0, -20.0, 0.0, 20.0, 30.0, 34.0):
            e = math.sqrt(1.0 - (h / 35.0) ** 2)
            plate.append((h * FIN * sr, fin_z(262.0 + 28.0 * (1 - e), 290.0) * sz, fin_z(318.0 - 10.0 * (1 - e), 290.0) * sz, (0.6 + 2.4 * e) * FIN))
        specs.append((V((s * FIN_SPAN * sr, 0.0, 0.0)), V((0.0, 1.0, 0.0)), V((s, 0.0, 0.0)), plate))
    return specs


def fins(kind, sz=1.0, sr=1.0):
    m = Mesh()
    for spec in fin_specs(kind, sz, sr):
        if kind in TAILS:
            fin(m, spec, CV, sec=SLAB, hinge=RUDDER * sz)
        else:
            fin(m, spec, CV)
    return m


def logo_fin(side, kind, sz=1.0, sr=1.0):
    """A logo square over the flat of a fin's section: a cross tail's upper fin ("cross"), the inverted Y's lower fin
    ("y"), or the H tail's end plate ("h")."""
    x, y, z = {"cross": (1.9, 33.0 * sr, 293.4 * sz), "y": (1.9, -51.0 * sr, 311.0 * sz)}.get(kind, (FIN_SPAN * sr + 1.5, 0.0, 290.0 * sz))
    half = (9.0 if kind == "h" else 8.0) * min(sz, sr)       # inside the flat every cross tail shares
    return logo_square(side, x, y, z, half)


# ---- the engines: a pusher nacelle on an outrigger off the flank, its middle at at

ENG_HALF = 9.0


def engine_name(side, n):
    return "%seng%d" % ("l" if side < 0 else "r", n + 1)


def nacelle(H, at, side):
    m = Mesh()
    x, y, z = at
    k = H.prof(z)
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
    x0, y0 = side * H.RX * k * 0.86, -H.RY * k * 0.5
    beam(m, (x0, y0, z - 5.0), (x - side * 3.0, y, z - 4.0), FS, 0.8)
    beam(m, (x0, y0, z + 5.0), (x - side * 3.0, y, z + 4.0), FS, 0.8)
    yu = y0 + 34.0   # the upper strut meets the envelope above the waist
    beam(m, (side * H.RX * k * 0.985 * math.sqrt(1.0 - (yu / (H.RY * k)) ** 2), yu, z), (x - side * 1.0, y + 3.0, z), FS, 0.6)   # ends inside the cowl, which is 4 m in radius here
    lattice(m, [(x0, y0, z - 5.0), (x0, y0, z + 5.0)], [(x - side * 3.0, y, z - 4.0), (x - side * 3.0, y, z + 4.0)], FG, 6, t=0.2, lace=0.2)
    return m


def propeller(at):
    m = Mesh()
    x, y, z = at
    zh = z + ENG_HALF
    tube(m, x, y, zh, zh + 1.8, 1.4, 0.2, FS, 8, cap1=FS)
    for i in range(3):
        b = Mesh()
        box(b, -0.55, 0.55, 0.9, 7.4, -0.12, 0.12, FS, top=True, bottom=True)
        put(m, b, rot(rz=120.0 * i) @ rot(ry=18.0), (x, y, zh + 0.6))
    return m


def nacelle_wreck(H, at, side, rng):
    m = A.charred(nacelle(H, at, side), rng, 0.8)
    x, y, z = at
    b = Mesh()
    box(b, -0.5, 0.5, 0.9, 5.0, -0.12, 0.12, CH, top=True, bottom=True)
    put(m, b, rot(rz=200.0) @ rot(rx=35.0), (x, y, z + ENG_HALF + 0.4))
    put(m, b, rot(rz=75.0) @ rot(rx=-20.0), (x, y, z + ENG_HALF + 0.4))
    return m


def hub(at):
    """The propeller's hub empty."""
    return tuple(at + V((0.0, 0.0, ENG_HALF + 0.6)))


def nacelle_stand_in(m, H, at, side):
    """A nacelle and its outrigger as a box and a beam, for the mid stand-in."""
    x, y, z = at
    box(m, x - 3.4, x + 3.4, y - 3.4, y + 3.4, z - ENG_HALF, z + ENG_HALF, ST, top=True, bottom=True)
    k = H.prof(z)
    beam(m, (side * H.RX * k * 0.86, -H.RY * k * 0.5, z), (x - side * 3.0, y, z), ST, 1.2)


def nacelle_collision(at):
    x, y, z = at
    return K.col_box(x - 4.4, x + 4.4, y - 6.4, y + 5.0, z - ENG_HALF - 1.6, z + ENG_HALF + 2.0)


# ---- the turrets: a seat, a cupola that traverses about the seat's axis, and guns or a rocket rack that elevate.
# Each is drawn about its seat's foot with its axis up and its barrels toward -Z (the cargo zeppelin's turret), then
# turned onto its mount: upside down under a car, about for one that looks aft.

TURRET_AT = 1.6                  # the traverse pivot over the seat's foot, the seat's top
GUN_AT = {False: 3.0, True: 5.0}  # the trunnions over the foot: a gun turret's, a flak turret's
MUZZLE = {False: 6.5, True: 3.6}  # the muzzle ahead of the trunnions


def turret_frame(ventral, aft):
    return rot(ry=180.0 if aft else 0.0) @ rot(rz=180.0 if ventral else 0.0)


def turret_seat(m, at, ventral=False, aft=False, sink=0.0):
    """The ring a turret stands on, its column sunk sink metres into its mount, into m."""
    b = Mesh()
    A.frustum(b, 0.0, 0.0, 3.6, 3.2, -sink, TURRET_AT, 14, ST, top=ST)
    K.cylinder(b, 0.0, 0.0, 3.6, -sink - 0.01, -sink, 14, ST, bottom=ST)
    put(m, b, turret_frame(ventral, aft), at)


def turret_parts(at, flak, barrels, ventral, aft, rng):
    """A turret on the seat at at: its cupola, its guns (a flak turret's rocket rack), the burnt cupola a dead one
    leaves, its hull, and its marks (traverse pivot, trunnions, muzzle) as points."""
    cupola, guns, R = Mesh(), Mesh(), turret_frame(ventral, aft)
    g, mz = GUN_AT[flak], MUZZLE[flak]
    if flak:
        # A low drum with a yoke, holding a rack of six rockets.
        A.frustum(cupola, 0.0, 0.0, 2.9, 2.6, TURRET_AT, TURRET_AT + 1.6, 14, FP, top=FP)
        for s in (-1, 1):
            box(cupola, min(s * 1.55, s * 1.95), max(s * 1.55, s * 1.95), TURRET_AT + 1.6, g + 0.3, -0.5, 0.5, FS)
        box(guns, -1.5, 1.5, g - 0.9, g + 0.9, -0.7, 0.7, FS, bottom=True)
        for x in (-0.85, 0.0, 0.85):
            for y in (g - 0.42, g + 0.42):
                tube(guns, x, y, 1.6, -2.6, 0.34, 0.34, FS, 10, cap0=FS)
                tube(guns, x, y, -2.6, -mz, 0.3, 0.04, WH, 8)
        box(guns, -1.55, 1.55, g - 0.95, g + 0.95, -2.3, -1.9, FS, bottom=True)
        top = g + 1.0
    else:
        A.frustum(cupola, 0.0, 0.0, 2.7, 1.7, TURRET_AT, TURRET_AT + 2.8, 12, FP, top=FP)
        K.face_on(cupola, (0.0, g, -2.25), (0, 0, -1), -1.2, 1.2, -0.5, 0.5, DK, lift=0.05)
        for x in ((-0.6, 0.6) if barrels == 2 else (0.0,)):
            tube(guns, x, g, -1.5, -4.4, 0.22, 0.2, FS, 8)
            tube(guns, x, g, -4.4, -mz, 0.13, 0.11, CA, 6, cap1=DK)
        box(guns, -1.0, 1.0, g - 0.35, g + 0.35, -2.6, -1.2, FS, bottom=True)
        top = TURRET_AT + 2.8
    wreck = A.charred(cupola, rng, 0.8)
    col = K.col_box(-3.4, 3.4, 0.0, top, -3.4, 3.4, R, at)
    marks = [tuple(V(at) + R @ V(p)) for p in ((0.0, TURRET_AT, 0.0), (0.0, g, 0.0), (0.0, g, -mz))]
    return K.moved(cupola, R, at), K.moved(guns, R, at), K.moved(wreck, R, at), col, marks


# ---- the hooks: a trapeze, a side crane and a stern crane. Each is drawn deployed, as a fixed base and an arm that
# carries the hook. crane_<kind>() returns (mesh, arm, pivot, col): arm the indices of the mesh's faces that move,
# pivot the arm's hinge, col the arm's own hull. The bake takes the mesh whole; swing() then parts the arm off it.
# Each kind's motion, deployed (as drawn) to stowed: the path, the seconds it takes and its end. TUNE.

SWINGS = {"side": ("rotation", 4.0, (0.0, -90.0, 0.0)), "trapeze": ("rotation", 3.0, (-90.0, 0.0, 0.0)),
          "stern": ("location", 5.0, (0.0, 0.0, -75.0))}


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


def crane_side(hook, gx, gy0, under, flank=1):
    """A lattice jib swung out from a mast on a gallery's flank: gx the gallery's half-width, gy0 its floor, under
    the envelope's underside. Drawn to starboard with its hook at hook; flank -1 turns it about the station to port.
    The jib swings aft about the mast to stow."""
    m = Mesh()
    x, y, z = hook
    # A bracket off the gallery, the mast up into the envelope, the cab, and the lattice jib out to starboard.
    box(m, gx, gx + 8.0, gy0 - 0.6, gy0, z - 5.0, z + 5.0, FS, bottom=True)
    for dz in (-4.0, 4.0):
        beam(m, (gx, gy0 - 6.0, z + dz), (gx + 8.0, gy0 - 0.6, z + dz), FS, 0.5)
    mx = gx + 4.0
    lattice(m, [(mx - 1.2, gy0, z - 1.2), (mx + 1.2, gy0, z - 1.2), (mx + 1.2, gy0, z + 1.2), (mx - 1.2, gy0, z + 1.2)],
            [(mx - 1.2, under(mx, z) + 0.5, z - 1.2), (mx + 1.2, under(mx, z) + 0.5, z - 1.2), (mx + 1.2, under(mx, z) + 0.5, z + 1.2), (mx - 1.2, under(mx, z) + 0.5, z + 1.2)], FG, 5, t=0.4)
    box(m, mx - 3.0, mx + 3.0, gy0 + 6.0, gy0 + 11.0, z - 3.5, z + 3.5, FP, top=True, bottom=True)
    for s in (-1, 1):
        K.face_on(m, (mx, gy0 + 9.0, z + s * 3.5), (0, 0, s), -2.2, 2.2, 0, 1.4, GL, lift=0.04)
    K.face_on(m, (mx + 3.0, gy0 + 9.0, z), (1, 0, 0), -2.6, 2.6, 0, 1.4, GL, lift=0.04)
    first = len(m.faces)
    jy0, jy1, tip = gy0 + 4.5, gy0 + 11.5, x + 1.2
    lattice(m, [(mx + 3.0, jy1, z - 1.6), (mx + 3.0, jy1, z + 1.6), (mx + 3.0, jy0, z + 1.6), (mx + 3.0, jy0, z - 1.6)],
            [(tip, gy0 + 10.4, z - 0.5), (tip, gy0 + 10.4, z + 0.5), (tip, gy0 + 9.2, z + 0.5), (tip, gy0 + 9.2, z - 0.5)], FG, 14, t=0.45)
    for dz in (-30.0, 30.0):
        zz = z + dz
        beam(m, (gx + 27.0, under(gx + 27.0, zz) + 0.3, zz), (tip - 1.0, gy0 + 10.6, z), CA, 0.2)
    beam(m, (mx, under(mx, z) + 0.5, z), (tip - 1.0, gy0 + 10.6, z), CA, 0.2)
    K.spoked(m, (x, gy0 + 9.8, z), 1.0, FS, n=12, spokes=4, t=0.14)
    walk = [(mx + 3.0, jy0 + 0.3, z - 0.5), (mx + 3.0, jy0 + 0.3, z + 0.5), (tip - 2.0, gy0 + 9.4, z + 0.5), (tip - 2.0, gy0 + 9.4, z - 0.5)]   # the walkway along the jib
    poly(m, walk, FS, (0, 1, 0))
    poly(m, walk, FS, (0, -1, 0))
    rail(m, walk[0], walk[3], FS, step=4.0)
    hook_block(m, hook, gy0 + 9.8)
    col = K.col_box(gx, x + 1.5, gy0 + 4.0, gy0 + 12.0, z - 2.0, z + 2.0)
    arm, pivot = range(first, len(m.faces)), (mx, gy0 + 9.0, z)
    if flank < 0:
        turn = rot(ry=180.0)
        m, col = K.moved(m, turn, pivot=(0.0, 0.0, z)), K.moved(col, turn, pivot=(0.0, 0.0, z))
        pivot = (-mx, gy0 + 9.0, z)
    return m, arm, pivot, col


def crane_trapeze(hook, fy):
    """A trapeze under an open bay in a floor at fy: the bay's leaves hang open beside a winch, and two short
    A-frames carry the bar the hook hangs from, short enough that the winch draws a hooked plane into the bay. The
    trapeze folds aft under the floor to stow."""
    m = Mesh()
    x, y, z = hook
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
    arm = []
    for s in (-1, 1):
        box(m, s * 3.4 - 0.3, s * 3.4 + 0.3, fy - 2.2, fy + 0.1, z - 1.0, z + 1.0, FS, bottom=True)
        first = len(m.faces)
        # The trapeze: two short A-frames to a bar, short enough that the winch draws a hooked plane into the bay.
        beam(m, (s * 5.0, fy, z - 6.0), (s * 3.6, fy - 9.0, z), FS, 0.5)
        beam(m, (s * 5.0, fy, z + 6.0), (s * 3.6, fy - 9.0, z), FS, 0.5)
        beam(m, (s * 4.3, fy - 4.5, z - 3.0), (s * 4.3, fy - 4.5, z + 3.0), FS, 0.3)
        arm += range(first, len(m.faces))
    first = len(m.faces)
    beam(m, (-4.6, fy - 9.0, z), (4.6, fy - 9.0, z), FS, 0.6)
    lattice(m, [(-4.6, fy - 9.0, z), (-4.3, fy - 4.5, z - 3.0)], [(4.6, fy - 9.0, z), (4.3, fy - 4.5, z - 3.0)], FG, 6, t=0.2, lace=0.2)
    hook_block(m, hook, fy - 1.0)
    arm += range(first, len(m.faces))
    col = K.col_box(-9.6, 9.6, fy - 9.4, fy, z - 8.0, z + 8.0)
    return m, arm, (0.0, fy, z), col


# A trapeze behind a hull door: its hinge bar this high over the floor, the door this far ahead of and aft of the hook, and
# the well's ceiling this far over the bar, so the folded trapeze lies inside and the door shuts under it.
TRAPEZE_RISE = 11.0
TRAPEZE_DOOR = (4.0, 26.0)
TRAPEZE_HEAD = 7.0


def crane_trapeze_in(hook, fy, well):
    """The trapeze stowed inside a car behind a door in its floor at fy, well the door's dark well: the A-frames and bar
    of crane_trapeze hung from a hinge bar TRAPEZE_RISE over the floor, so the trapeze folds aft up into the well."""
    m = K.moved(well)
    x, y, z = hook
    py, by = fy + TRAPEZE_RISE, y + 4.5
    beam(m, (-6.0, py, z), (6.0, py, z), FS, 0.6)
    for s in (-1, 1):
        beam(m, (s * 5.6, py, z), (s * 5.6, py + TRAPEZE_HEAD, z), FS, 0.4)
    K.wheel(m, (0, py + 1.6, z), 1.1, 5.0, FG, 12)
    first = len(m.faces)
    mid = (py + by) / 2
    for s in (-1, 1):
        beam(m, (s * 5.0, py, z - 6.0), (s * 3.6, by, z), FS, 0.5)
        beam(m, (s * 5.0, py, z + 6.0), (s * 3.6, by, z), FS, 0.5)
        beam(m, (s * 4.3, mid, z - 3.0), (s * 4.3, mid, z + 3.0), FS, 0.3)
    beam(m, (-4.6, by, z), (4.6, by, z), FS, 0.6)
    lattice(m, [(-4.6, by, z), (-4.3, mid, z - 3.0)], [(4.6, by, z), (4.3, mid, z - 3.0)], FG, 10, t=0.2, lace=0.2)
    hook_block(m, hook, py - 0.5)
    col = K.col_box(-5.5, 5.5, by - 0.4, py, z - 6.0, z + 6.0)
    return m, range(first, len(m.faces)), (0.0, py, z), col


def crane_stern(hook):
    """A three-chord lattice boom out of the tail cone, 75 m forward of its hook, with a planked gangway along its
    top chord, a platform at its end and a ladder down beside the cable. The boom draws forward into the hull to
    stow; the hatch it leaves by stays."""
    m = Mesh()
    x, y, z = hook
    z0, z1 = z - 75.0, z + 1.0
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
    hatch = len(m.faces)
    # The hatch the gangway starts at, where it leaves the cone.
    K.obox(m, (0, gy0, z0 - 6.0), (0, 0, 1), -1.0, 1.0, 0, 2.2, -0.3, 0.3, FS)
    K.face_on(m, (0, gy0, z0 - 6.0), (0, 0, 1), -0.8, 0.8, 0.1, 2.0, DK, lift=0.32)
    first = len(m.faces)
    box(m, -2.6, 2.6, gy1 - 0.3, gy1 - 0.1, z1 - 3.0, z1 + 3.0, FS, top=False, bottom=True)
    poly(m, [(-2.6, gy1 - 0.1, z1 - 3.0), (2.6, gy1 - 0.1, z1 - 3.0), (2.6, gy1 - 0.1, z1 + 3.0), (-2.6, gy1 - 0.1, z1 + 3.0)], DE, (0, 1, 0))
    rail(m, (-2.6, gy1 - 0.1, z1 + 3.0), (2.6, gy1 - 0.1, z1 + 3.0), FS)
    for s in (-1, 1):
        rail(m, (s * 2.6, gy1 - 0.1, z1 - 3.0), (s * 2.6, gy1 - 0.1, z1 + 3.0), FS)
    K.spoked(m, (0.0, 1.6, z), 0.9, FS, n=12, spokes=4, t=0.14)
    ladder(m, (1.4, y + 1.0, z), (1.4, gy1 - 0.1, z), FS, (0, 0, 1))
    beam(m, (1.4, y + 1.0, z), (0.4, y + 3.6, z), FS, 0.12)
    hook_block(m, hook, 1.6)
    col = K.col_box(-3.0, 3.0, -4.0, 8.5, z0, z + 4.0)
    return m, list(range(hatch)) + list(range(first, len(m.faces))), (0.0, 0.0, z0), col


def swing(obj, name, kind, arm, pivot, flank=1):
    """Parts the arm (face indices, as crane_<kind> gave them) off the baked obj[name] into obj[name + "_arm"],
    hinges it and its hull col_<name>_arm on pivot, and keys the action name: from deployed, as drawn, to stowed.
    The hook point hangs under the arm (the rigger's ParentOf), so it follows."""
    import bmesh
    base = obj[name]
    moving = base.copy()
    moving.data = base.data.copy()
    moving.name = moving.data.name = name + "_arm"
    bpy.context.scene.collection.objects.link(moving)
    keep = set(arm)
    for o, drop in ((base, keep), (moving, set(range(len(base.data.polygons))) - keep)):
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.faces[i] for i in sorted(drop)], context="FACES")
        bm.to_mesh(o.data)
        bm.free()
    obj[moving.name] = moving
    hinge(moving, pivot)
    hinge(obj["col_" + moving.name], pivot)
    path, seconds, end = SWINGS[kind]
    end = tuple(a * flank for a in end) if kind == "side" else end
    action(moving, name, path, [(0.0, (0.0, 0.0, 0.0)), (seconds, end)])


def stow(obj, name, kind, flank=1, stowed=True):
    """Poses obj[name + "_arm"] stowed, or back as drawn, for a review cell."""
    import mathutils
    o = obj[name + "_arm"]
    path, _, (x, y, z) = SWINGS[kind]
    if kind == "side":
        y *= flank
    o.rotation_euler = [math.radians(a) for a in (x, -z, y)] if path == "rotation" and stowed else (0.0, 0.0, 0.0)
    if path == "location":
        o.location = o.location + mathutils.Vector((x, -z, y)) * (1 if stowed else -1)


# ---- cargo bay doors: two leaves under a floor, hinged at their outer edges, shut as drawn

DOORS = "bay_doors"


def bay_doors(near, gx, fy, z, half=8.0):
    """A bay in a floor at fy, gx either side of the middle and half along it: its dark opening goes into near, and
    the two leaves that shut it come back as (left mesh, left hinge, right mesh, right hinge)."""
    K.face_on(near, (0, fy, z), (0, -1, 0), -gx, gx, -half, half, DK, lift=0.05)
    out = []
    for s in (-1, 1):
        leaf = Mesh()
        x0, x1 = sorted((0.0, s * gx))
        box(leaf, x0, x1, fy - 0.45, fy - 0.15, z - half, z + half, FP, top=True, bottom=True)
        for dz in np.arange(-half + 2.0, half - 1.0, 4.0):
            box(leaf, x0, x1, fy - 0.6, fy - 0.45, z + dz - 0.15, z + dz + 0.15, FS, bottom=True)
        out += [leaf, (s * gx, fy - 0.3, z)]
    return out


def open_doors(o, side):
    """Keys a leaf's swing open, 80 degrees down about its hinge, as the shared action DOORS."""
    action(o, DOORS, "rotation", [(0.0, (0.0, 0.0, 0.0)), (2.0, (0.0, 0.0, 80.0 * side))])


# ---- the gallery: one long car under the keel, a keel-boat body in the hull's canvas, so it takes the owner's paint, with a
# wall along its upper flanks that is plated and glazed over each deck. GALLERY is its section down one flank to the keel,
# each point a (half-width share, depth share from the top) measured off the original's lower unit; the first pair is the
# wall, standing from inside the envelope, and holds its depth into the ends.

GALLERY = ((0.93, 0.0), (0.93, 0.2), (1.0, 0.47), (0.73, 0.81), (0.42, 0.94), (0.27, 1.0), (0.0, 1.0))
GALLERY_STEP = 6.0     # the body's ring spacing along its full section, metres
PANE = (3.0, 1.2)      # the deck windows' spacing along the wall and their half-width
# Each end as (its length, a share of the gallery's, and (share of that length from the end, width share, depth share)
# stations), measured off the original: the bow closes to an edge under the envelope, the stern to a blunt face on it.
GALLERY_BOW = (0.117, ((0.0, 0.03, 0.24), (0.03, 0.12, 0.37), (0.15, 0.43, 0.59), (0.27, 0.61, 0.72), (0.51, 0.85, 0.895), (1.0, 1.0, 1.0)))
GALLERY_STERN = (0.131, ((0.0, 0.4, 0.5), (0.115, 0.41, 0.55), (0.23, 0.78, 0.62), (0.42, 0.97, 0.62), (0.55, 0.98, 0.82), (0.77, 0.99, 0.95), (1.0, 1.0, 1.0)))
# The floor's two door leaves as (first ring point, last ring point, hinge point, side): keel to hinge, hinged on the lower
# chamfer where the original's bay doors are.
GALLERY_FLOOR = ((4, 6, 4, 1), (6, 8, 8, -1))
GALLERY_HINGE = GALLERY[4]


def gallery_ring(H, x, y1, h, z, fw=1.0, fd=1.0):
    """The gallery's section at z, starboard wall top round the keel to port's: x its half-width, y1 its top, h its
    depth, drawn in to fw of its width and fd of its depth where it closes toward an end."""
    wd = GALLERY[1][1]
    pts = []
    for xs, d in GALLERY + tuple((-xs, d) for xs, d in GALLERY[-2::-1]):
        px = xs * x * fw
        depth = d * h if d <= wd else (wd + (d - wd) * (fd - wd) / (1.0 - wd)) * h
        pts.append(V((px, H.under(px, z) + 0.5 if d == 0 else y1 - depth, z)))
    return pts


def gallery(m, H, x, y0, y1, z0, z1, decks, doors=()):
    """A gallery x either side of the middle, from its floor y0 to its top y1 and from z0 to z1, into m. decks are (z0, z1)
    stretches whose wall carries two rows of windows; where one holds the bow, the bow's wall is glazed as its bridge.
    doors are (z0, z1) stretches of the full section whose floor is left open; returns each one's hull_door leaves."""
    h = y1 - y0
    bow, stern = GALLERY_BOW[0] * (z1 - z0), GALLERY_STERN[0] * (z1 - z0)
    wall = GALLERY[0][0] * x

    def form(z):
        """The section's (width, depth) shares at z, 1 between the ends."""
        for u, (_, table) in (((z - z0) / bow, GALLERY_BOW), ((z1 - z) / stern, GALLERY_STERN)):
            if u < 1.0:
                return tuple(float(np.interp(u, [t[0] for t in table], [t[i] for t in table])) for i in (1, 2))
        return 1.0, 1.0

    ring = lambda z: gallery_ring(H, x, y1, h, z, *form(z))
    ends = [u * u for u in np.linspace(0.0, 1.0, 13)]
    mid = np.linspace(z0 + bow, z1 - stern, max(2, int(math.ceil((z1 - z0 - bow - stern) / GALLERY_STEP)) + 1))
    edges = [z for d in list(decks) + list(doors) for z in d if z0 + bow < z < z1 - stern]
    zs = sorted(set([z0 + bow * u for u in ends] + [float(z) for z in mid] + edges + [z1 - stern * u for u in ends]))
    on_deck = lambda z: any(a <= z <= b for a, b in decks)
    shut = {i for first, last, _, _ in GALLERY_FLOOR for i in range(first, last)}
    rings = [ring(z) for z in zs]
    n = len(rings[0])
    centre = (0.0, y1 - 0.4 * h)
    for za, zb, a, b in zip(zs, zs[1:], rings, rings[1:]):
        zm = (za + zb) / 2
        bridge = zm < z0 + bow and on_deck(zm)
        for i in range(n - 1):
            if i in shut and any(d0 <= zm <= d1 for d0, d1 in doors):
                continue
            q = [a[i], a[i + 1], b[i + 1], b[i]]
            k = (GL if bridge else PL) if i in (0, n - 2) and on_deck(zm) else CV
            mx, my = (q[0][0] + q[1][0]) / 2, (q[0][1] + q[1][1]) / 2
            poly(m, q, k, V((mx - centre[0], my - centre[1], 0.0)))
        if bridge and za > z0:
            # The bridge's mullions, one at each ring across the glazed bow.
            for i in (0, n - 1):
                beam(m, a[1 if i == 0 else n - 2], a[i], ST, 0.3)
    # Each end face starts at the keel: a face is wound by its first corner, and the wall's foot is a reflex one.
    k = n // 2
    poly(m, rings[0][k:] + rings[0][:k], CV, (0, 0, -1))
    poly(m, rings[-1][k:] + rings[-1][:k], CV, (0, 0, 1))
    yb = y1 - GALLERY[1][1] * h
    for d0, d1 in decks:
        for s in (-1, 1):
            # The sill under the windows is painted on the straight wall, not built, so nothing runs past the ends.
            a, b = max(d0, z0 + bow), min(d1, z1 - stern)
            if a < b:
                K.face_on(m, (s * wall, yb, (a + b) / 2), (s, 0, 0), -(b - a) / 2, (b - a) / 2, 0.0, 0.6, ST, lift=0.02)
            for z in np.arange(d0 + PANE[0] / 2, d1, PANE[0]):
                if form(z)[0] < 0.98:
                    continue
                top = H.under(wall, z) - 1.0
                for v0, v1 in ((1.0, 2.8), (4.0, min(8.0, top - yb))):
                    K.face_on(m, (s * wall, yb, z), (s, 0, 0), -PANE[1] - 0.2, PANE[1] + 0.2, v0 - 0.2, v1 + 0.2, ST, lift=0.02)
                    K.face_on(m, (s * wall, yb, z), (s, 0, 0), -PANE[1], PANE[1], v0, v1, GL, lift=0.04)
    return [hull_door(ring, d0, d1, GALLERY_FLOOR, centre) for d0, d1 in doors]


# ---- a hull door: a stretch of a lofted hull's own skin, cut out and hung on a hinge along one edge, so it is shut flush
# in the hull's shape and canvas and opens as a hangar bay's leaves do. The dark well behind it closes the opening.

DOOR_T = 0.3               # a leaf's thickness, its inside plated
DOOR_SWING = (1.5, 90.0)   # a door opens this many degrees over this many seconds, before the part behind it moves


def hull_door(ring, za, zb, leaves, centre):
    """The leaves of a door in a hull lofted through ring(z), over za to zb: per leaf (first, last, hinge, side), the
    hull's faces from ring point first to last, canvas outside and plate DOOR_T inside. Returns (mesh, hinge, side) per
    leaf: the hinge on its ring point midway along, side +1 for a leaf that swings down to starboard about it."""
    a, b = ring(za), ring(zb)

    def inside(p):
        c = V((centre[0], centre[1], p[2]))
        return p + (c - p) * DOOR_T / np.linalg.norm(c - p)

    ai, bi = [inside(p) for p in a], [inside(p) for p in b]
    out = []
    for first, last, at, side in leaves:
        leaf = Mesh()
        for i in range(first, last):
            mid = (a[i] + a[i + 1]) / 2
            o = V((mid[0] - centre[0], mid[1] - centre[1], 0.0))
            poly(leaf, [a[i], a[i + 1], b[i + 1], b[i]], CV, o)
            poly(leaf, [ai[i], ai[i + 1], bi[i + 1], bi[i]], ST, -o)
            poly(leaf, [a[i], a[i + 1], ai[i + 1], ai[i]], ST, (0, 0, -1))
            poly(leaf, [b[i], b[i + 1], bi[i + 1], bi[i]], ST, (0, 0, 1))
        for i, j in ((first, first + 1), (last, last - 1)):
            poly(leaf, [a[i], b[i], bi[i], ai[i]], ST, a[i] - a[j])
        out.append((leaf, (a[at][0], a[at][1], (za + zb) / 2), side))
    return out


def door_well(ring, za, zb, first, last, top):
    """The dark well behind a door over za to zb in a hull lofted through ring(z): walls up from ring points first and last
    to top, its two ends and its ceiling, each facing in, so an open door shows no inside of the hull."""
    m = Mesh()
    za, zb = za + 0.05, zb - 0.05
    for z, o in ((za, 1), (zb, -1)):
        r = ring(z)[first:last + 1]
        poly(m, r + [V((r[-1][0], top, z)), V((r[0][0], top, z))], DK, (0, 0, o))
    for p in (ring(za)[first], ring(za)[last]):
        poly(m, [(p[0], p[1], za), (p[0], p[1], zb), (p[0], top, zb), (p[0], top, za)], DK, (-p[0], 0, 0))
    xs = (ring(za)[first][0], ring(za)[last][0])
    poly(m, [(xs[0], top, za), (xs[1], top, za), (xs[1], top, zb), (xs[0], top, zb)], DK, (0, -1, 0))
    return m


def door_motion(o, name, hinge_at, side, hold=0.0):
    """Hinges a door leaf and keys it into the action name of the part behind it: open from 0 s to hold, while that part
    moves, then shut over DOOR_SWING. Played backward, the door opens before the part comes out."""
    hinge(o, hinge_at)
    seconds, angle = DOOR_SWING
    open_ = (0.0, 0.0, angle * side)
    action(o, name, "rotation", [(0.0, open_), (hold, open_), (hold + seconds, (0.0, 0.0, 0.0))])


# ---- the battery: a plated casemate on the flank, its gun ports shut by doors hinged along their tops, and a gun
# behind each port. The deploy action swings the doors up and out, then runs the guns out through the ports; the
# retract is the same action played backward. Each gun's origin is its muzzle, which is where its rounds leave.

PORT = (2.0, 1.6)            # a gun port's half-width along the hull and half-height
DOOR = (2.2, 1.9, 0.3)       # a door's half-width, half-height and thickness, over its port
GUN_PITCH = 9.0              # the guns' spacing along the hull
GUN_RUN = 3.6                # how far a gun runs out
DOOR_OPEN = 100.0            # how far a door swings, degrees up and out from shut
DEPLOY = (2.5, (1.0, 4.0))   # the doors swing from 0 s to the first; the guns run between the pair


def battery(H, side, z, y, guns):
    """A battery of guns on the flank side (+1 starboard) about z, its ports at height y. Returns its casemate and,
    per gun bow first, (gun, door, gun hull, muzzle, door hinge): the gun and its hull drawn stowed, the door shut."""
    zs = [z + GUN_PITCH * (i - (guns - 1) / 2) for i in range(guns)]
    z0, z1 = zs[0] - DOOR[0] - 2.3, zs[-1] + DOOR[0] + 2.3

    def flank(yy, zz):
        k = H.prof(zz)
        return H.RX * k * math.sqrt(max(0.0, 1.0 - (yy / (H.RY * k)) ** 2))

    reach = [flank(yy, zz) for yy in (y - 4.2, y + 4.2) for zz in (z0, z1)]
    face, back = max(reach) + 0.6, min(reach) - 1.5
    casemate = Mesh()
    box(casemate, min(side * back, side * face), max(side * back, side * face), y - 4.2, y + 4.2, z0, z1, PL, bottom=True)
    out = []
    for zg in zs:
        K.face_on(casemate, (side * face, y, zg), (side, 0, 0), -PORT[0], PORT[0], -PORT[1], PORT[1], DK, lift=0.03)
        muzzle = V((side * (face - 0.4), y, zg))
        # Drawn along +Z from the breech to the muzzle at the origin, then turned so +Z points out of the flank.
        g = Mesh()
        tube(g, 0.0, 0.0, -6.4, -0.5, 0.42, 0.32, FS, 10, cap0=FS)
        tube(g, 0.0, 0.0, -0.5, 0.0, 0.4, 0.4, FS, 10, cap1=DK)
        box(g, -0.9, 0.9, -1.0, 0.55, -8.0, -5.0, FS, bottom=True)
        R = rot(ry=90.0 * side)
        door = Mesh()
        x0, x1 = side * face, side * (face + DOOR[2])
        box(door, min(x0, x1), max(x0, x1), y - DOOR[1], y + DOOR[1], zg - DOOR[0], zg + DOOR[0], FP, bottom=True)
        out.append((K.moved(g, R, muzzle), door, K.col_box(-0.9, 0.9, -1.0, 0.6, -8.0, 0.0, R, muzzle), tuple(muzzle),
                    (side * (face + DOOR[2] / 2), y + DOOR[1], zg)))
    return casemate, out


def battery_motion(name, side, gun, gun_hull, door, muzzle, hinge_at):
    """Hinges one gun of a battery (its hull with it) and its door and keys them into the battery's action name."""
    hinge(gun, muzzle)
    hinge(gun_hull, muzzle)
    hinge(door, hinge_at)
    swing, (g0, g1) = DEPLOY
    action(door, name, "rotation", [(0.0, (0.0, 0.0, 0.0)), (swing, (0.0, 0.0, side * DOOR_OPEN)), (g1, (0.0, 0.0, side * DOOR_OPEN))])
    action(gun, name, "location", [(0.0, (0.0, 0.0, 0.0)), (g0, (0.0, 0.0, 0.0)), (g1, (side * GUN_RUN, 0.0, 0.0))])


# ---- the hangar bay: a plated well hung under a floor, its opening shut by two leaves hinged at its outer edges. The
# open action swings both leaves down; the close is the same action played backward. Planes leave from the origin mark
# under the opening, clear of the well's hull.

BAY = (8.0, 11.0, 3.0)    # the opening's half-width and half-length, and how deep the well hangs under its floor
BAY_RIM = 1.2             # the casing's wall outside the opening
BAY_OPEN = (2.5, 90.0)    # the leaves swing down this many degrees over this many seconds
BAY_DROP = 9.0            # the launch origin under the opening


def hangar(fy, z, hx, rng):
    """A hangar bay in a floor at fy about z, its opening hx either side of the middle. Returns its casing, the burnt
    casing a wrecked bay leaves, its two leaves as ((mesh, hinge, side) port, starboard), its launch origin and its hull."""
    _, hz, depth = BAY
    yb = fy - depth
    X, z0, z1 = hx + BAY_RIM, z - hz - BAY_RIM, z + hz + BAY_RIM
    casing = Mesh()
    box(casing, -X, X, yb, fy + 3.0, z0, z1, PL, bottom=True)
    K.face_on(casing, (0, yb, z), (0, -1, 0), -hx, hx, -hz, hz, DK, lift=0.05)
    for s in (-1, 1):
        beam(casing, (s * hx, yb - 0.2, z - hz), (s * hx, yb - 0.2, z + hz), ST, 0.35)
        beam(casing, (-hx, yb - 0.2, z + s * hz), (hx, yb - 0.2, z + s * hz), ST, 0.35)
        for dz in np.arange(-hz, hz + 0.1, 5.5):
            K.obox(casing, (s * X, yb, z + dz), (s, 0, 0), -0.3, 0.3, 0, fy + 3.0 - yb, 0, 0.3, ST)
    doors = []
    for s in (-1, 1):
        leaf = Mesh()
        x0, x1 = sorted((0.0, s * hx))
        box(leaf, x0, x1, yb - 0.45, yb - 0.15, z - hz, z + hz, FP, top=True, bottom=True)
        for dz in np.arange(-hz + 2.0, hz - 1.0, 4.0):
            box(leaf, x0, x1, yb - 0.6, yb - 0.45, z + dz - 0.15, z + dz + 0.15, FS, bottom=True)
        doors.append((leaf, (s * hx, yb - 0.3, z), s))
    col = K.col_box(-X, X, yb, fy + 3.0, z0, z1)
    return casing, A.charred(casing, rng, 0.8), doors, (0.0, yb - BAY_DROP, z), col


def hangar_in(fy, z, hx, well, rng):
    """A hangar bay behind a door in a car's floor at fy about z, its opening hx either side of the middle and well the
    door's dark well, which is its casing. Returns its casing, the burnt casing, its launch origin and its hull, which
    stands a little under the floor so a shot at the shut door reaches the bay."""
    _, hz, depth = BAY
    X = hx + BAY_RIM
    casing = K.moved(well)
    return casing, A.charred(casing, rng, 0.8), (0.0, fy - BAY_DROP, z), K.col_box(-X, X, fy - 1.5, fy + depth, z - hz - BAY_RIM, z + hz + BAY_RIM)


def hangar_motion(name, leaf, hinge_at, side):
    """Hinges one leaf of a bay and keys its swing down into the bay's open action name."""
    hinge(leaf, hinge_at)
    action(leaf, name, "rotation", [(0.0, (0.0, 0.0, 0.0)), (BAY_OPEN[0], (0.0, 0.0, BAY_OPEN[1] * side))])


# ---- the logo squares: UV 0..1 across the square, v up, material logo

def logo_flank(H, side, half=17.0, phi=math.radians(30.0), n=12, rho=50.0, z0=0.0):
    """A square laid on the envelope's flank about z0, phi above the waist; rho is the radius that turns its
    height into an angle."""
    m = Mesh()
    for i in range(n):
        for j in range(n):
            q, uv = [], []
            for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                u, v = a / n, b / n
                z = -(u - 0.5) * 2 * half * side      # read left to right from outside on either flank
                if z0:
                    z += z0
                th = phi + (v - 0.5) * 2 * half / rho
                p = H.hull(th, z, off=0.5)   # clear of the hull at a kilometre's depth precision
                q.append(V((p[0] * side, p[1], z)))
                uv.append((u, v))
            m.face(q, uv, 0, V((side, 0.4, 0.0)))
    return m


def logo_square(side, x, y, z, half):
    """A flat square facing side across X, about (side * x, y, z)."""
    m = Mesh()
    q, uv = [], []
    for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
        q.append(V((side * x, y + (v - 0.5) * 2 * half, z - (u - 0.5) * 2 * half * side)))
        uv.append((u, v))
    m.face(q, uv, 0, V((side, 0.0, 0.0)))
    return m


# ---- debris

def debris(rng, r=48.0):
    """What a falling hull sheds: lengths of ring girder of radius r, a longitudinal, torn canvas. Each about
    its own middle."""
    out = []
    for i in range(4):
        d = Mesh()
        a0 = rng.uniform(0, 2 * math.pi)
        n = int(rng.integers(4, 8))
        pts_o = [V((r * math.cos(a0 + 0.17 * k), r * math.sin(a0 + 0.17 * k), 0.0)) for k in range(n + 1)]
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


# ---- the paint masks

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


def bake_masks(B, objs, canvas_faces, out_dir, everything, name, layouts, is_fin, size=2048, is_car=None):
    """Bakes each atlas texel's position and whether it is canvas (canvas_faces: per object, per polygon), then
    writes <name>_mask_<layout>.jpg.bin for each of layouts. A layout is fn(z, a, th, fin), the owner colour 1 to 3
    (0 bare) of each canvas texel at z along the hull, a degrees above the waist, th round the hull; fin marks the
    texels is_fin(x, y, z) finds on a fin. With is_car, a layout is fn(z, a, th, fin, car) and car marks the texels
    is_car(x, y, z) finds on a gallery."""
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
    fin = painted & is_fin(x, y, z)
    a = np.degrees(np.arctan2(y, np.abs(x)))
    th = np.arctan2(y, x)
    # A ragged edge: the boundaries wander a metre or so with the position.
    zz = z + 1.2 * np.sin(x * 0.37 + y * 0.53) + 0.8 * np.sin(y * 0.91 + z * 0.11)
    aa = a + 0.9 * np.sin(z * 0.23) + 0.6 * np.sin(z * 0.71 + x * 0.3)
    car = None if is_car is None else painted & is_car(x, y, z)
    for layout, fn in layouts.items():
        slot = np.where(painted, fn(zz, aa, th, fin) if car is None else fn(zz, aa, th, fin, car), 0)
        rgb = np.stack([(slot == k).astype(np.float32) for k in (1, 2, 3)], axis=2)
        rgb = B._dilate(rgb, covered, steps=6)
        B._write_jpeg(os.path.join(out_dir, "%s_mask_%s.jpg.bin" % (name, layout)), rgb, 90)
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


def smooth(objs):
    """Welds each canvas object and shades it smooth, sharp past 40 degrees."""
    for o in objs:
        weld(o)
        o.data.polygons.foreach_set("use_smooth", [True] * len(o.data.polygons))
        o.data.set_sharp_from_angle(angle=math.radians(40.0))


def arg_parser():
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.join(HERE, "models"))
    p.add_argument("--render", help="folder for the review cells (a folder named for the model is made in it)")
    p.add_argument("--data-root", default=os.environ.get("CSVM_DATA_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(HERE))))
    p.add_argument("--photos", help="the Poly Haven downloads (MATERIALS.md); default <data-root>/.scratchKeep/appalachia-brief/e11/polyhaven")
    p.add_argument("--hull-size", type=int, default=4096, help="the hull atlas's side in texels")
    p.add_argument("--fit-size", type=int, default=2048, help="the fittings atlas's side in texels")
    p.add_argument("--chapter")
    return p


def argv():
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def scene(args):
    """A fresh scene with the photo materials and the bake set up for a ship. Returns (B, photo materials,
    collision material, logo material)."""
    import model_bake as B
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
    return B, mats, col_mat, logo_mat


def objects(B, meshes, logos, cols, mats, col_mat, logo_mat):
    """The scene's objects by node name: meshes on the photo materials, logos on logo, cols on collision."""
    obj = {}
    for name, mesh in meshes:
        obj[name] = cb.to_object(name, mesh, 0, mats)
        B.flip_uv0(obj[name])
    for name, mesh in logos.items():
        obj[name] = cb.to_object(name, mesh, 0, logo_mat)
        obj[name].data.uv_layers.remove(obj[name].data.uv_layers["UV1"])
    for name, mesh in cols.items():
        obj[name] = cb.to_object(name, mesh, 0, col_mat)
    return obj


def export(obj, marks, out, name):
    """Writes models/<name>.glb.bin with the marks as empties; returns its path."""
    objs = list(obj.values())
    for mark_name, (x, y, z) in marks.items():
        mark = bpy.data.objects.new(mark_name, None)
        mark.location = (x, -z, y)
        bpy.context.scene.collection.objects.link(mark)
        objs.append(mark)
    return cb.export(objs, out, "", name, image_format="NONE")


# ---- moving parts

def hinge(o, pivot):
    """Stands o's origin on pivot, a point in the gamez frame, and leaves its faces where they were. A moving part
    turns about its origin, so pivot is its hinge. The part's own hull takes the same hinge, as it hangs under it."""
    import mathutils
    at = mathutils.Vector((pivot[0], -pivot[2], pivot[1]))
    o.data.transform(mathutils.Matrix.Translation(-at))
    o.location = at


def action(o, name, path, keys):
    """Gives o the action name, which the model file carries as the animation of that name. keys are (seconds,
    (x, y, z)) in the gamez frame, the first at 0 s and at rest: path "rotation" turns about the hinge in degrees,
    "location" moves it off its rest in metres. Linear between keys. Objects that move together share the name."""
    import mathutils
    fps =bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
    rest = o.location.copy()
    data = o.animation_data_create()
    data.action = bpy.data.actions.get(name) or bpy.data.actions.new(name)
    edit = bpy.context.preferences.edit
    keep, edit.keyframe_new_interpolation_type = edit.keyframe_new_interpolation_type, "LINEAR"
    for t, (x, y, z) in keys:
        if path == "rotation":
            o.rotation_euler = [math.radians(a) for a in (x, -z, y)]
            o.keyframe_insert("rotation_euler", frame=t * fps)
        else:
            o.location = rest + mathutils.Vector((x, -z, y))
            o.keyframe_insert("location", frame=t * fps)
    edit.keyframe_new_interpolation_type = keep
    # The action leaves the object for an NLA track of its own, which the exporter writes as one animation. The track
    # is muted so the file's rest pose (the exporter's frame 0) is the object's own.
    track = data.nla_tracks.new()
    track.name = name
    strip = track.strips.new(name, 0, data.action)
    strip.action_slot = data.action_slot
    track.mute = True
    data.action = None
    o.location, o.rotation_euler = rest, (0.0, 0.0, 0.0)


# ---- review renders

def review(obj, out):
    """A sunlit scene and a camera for review cells under out. Returns show(names), aim(target, direction,
    distance) in the gamez frame and shot(file stem)."""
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

    return show, aim, shot


def tint(obj, envelope, mask_path, colours):
    """Tints the hull atlas's material as the game will: the mask's three channels choose colours (sRGB 0..255)
    over the canvas, which keeps its shading. Returns a function that takes the tint off again."""
    mat = obj[envelope].data.materials[0]
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
    lin = lambda c: tuple((v / 255.0 / 12.92) if v / 255.0 <= 0.04045 else ((v / 255.0 + 0.055) / 1.055) ** 2.4 for v in c)
    mask = nt.nodes.new("ShaderNodeTexImage")
    mask.image = bpy.data.images.load(mask_path)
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
    return lambda: nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
