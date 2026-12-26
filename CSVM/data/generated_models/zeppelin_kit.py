"""The blocks every generated zeppelin is built from: cargo_hull.py's own hull and zeppelin.py's classes.

A hull is an envelope lofted round a profile, cut into sections (one gas bag each) with the rib frame a burnt
section leaves, plus nacelles, fins, stand-ins, collision hulls, debris, logo squares and the owner-paint masks.
Everything is drawn in the gamez frame: metres, Y up, the bow toward -Z, starboard +X, the origin at the
envelope's middle. A script calls nothing here before importing it; the material table is configured on import.
"""

import argparse
import itertools
import json
import math
import os
import struct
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
    # Scorched metal: a burnt part keeps its plates' grain under the soot, so a wreck still reads as structure.
    ("fit_burnt", "rusty_metal_sheet", 20.0, (1.0, 1.0, 1.0), (0.17, 0.15, 0.14), 0.85),
    # A gallery's wall: its floors of windows painted on the plate (gallery_skin), as the original's zep_russ_skin2 holds them.
    ("hull_gallery", "GEN:gallery", 1.0, (1.0, 1.0, 1.0), None, 0.0),
]
CLEAN = ("hull_canvas", "hull_tape")
M = {name: i for i, (name, *_) in enumerate(MATS)}
CH = M["char"]
K.configure([t for _, _, t, *_ in MATS], CH)
CV, TP, PL, ST, GI, DK, GL = (M[k] for k in ("hull_canvas", "hull_tape", "hull_plate", "hull_steel", "hull_girder", "hull_dark", "hull_glass"))
DE, WH, CA, FS, FP, FG = (M[k] for k in ("hull_deck", "hull_white", "hull_cable", "fit_steel", "fit_plate", "fit_girder"))
BAG = M["hull_bag"]
BURNT = M["fit_burnt"]
GW = M["hull_gallery"]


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


def lattice_runs(a, b, panels, t=0.5, lace=0.25):
    """lattice()'s timbers, each (from, to, thickness)."""
    a, b = [V(p) for p in a], [V(p) for p in b]
    n, out = len(a), [(p, q, t) for p, q in zip(a, b)]
    for c in range(n):
        d = (c + 1) % n
        if n == 2 and c == 1:
            break
        for i in range(panels):
            u0, u1 = i / panels, (i + 1) / panels
            p0, p1 = (a[c], a[d]) if i % 2 == 0 else (a[d], a[c])
            q0, q1 = (b[c], b[d]) if i % 2 == 0 else (b[d], b[c])
            out.append((p0 + (q0 - p0) * u0, p1 + (q1 - p1) * u1, lace))
    return out


def lattice(m, a, b, k, panels, t=0.5, lace=0.25):
    """A lattice girder: chords from each point of a to the same of b, laced zigzag between neighbouring chords."""
    for p, q, w in lattice_runs(a, b, panels, t, lace):
        beam(m, p, q, k, w)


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


class Body:
    """A body lofted along z about (cx, cy) through stations (z, r, crown, p) or (z, r, crown, p, keel), bow first: each
    section a half ellipse r wide and keel (else r) deep below the axis and, above it, a superellipse of exponent p up to
    crown, so a back can flatten into a deck a turret's seat stands in. Its ring points are tube()'s, so a round station
    meets a tube of the same radius, and with n twice Hull.sides an elliptic one meets the envelope's ring point for point."""

    def __init__(self, cx, cy, stations, n=12):
        self.cx, self.cy, self.stations, self.n = cx, cy, stations, n

    def ring(self, z, r, crown, p, keel=None):
        pts = []
        for i in range(self.n):
            ca, sa = math.cos(2 * math.pi * i / self.n), math.sin(2 * math.pi * i / self.n)
            if sa > 1e-9:
                ca, sa = math.copysign(abs(ca) ** (2.0 / p), ca), crown / r * sa ** (2.0 / p)
            elif keel is not None:
                sa *= keel / r
            pts.append(V((self.cx + r * ca, self.cy + r * sa, z)))
        return pts

    def mesh(self, m, k, ends=(0.0, 0.0)):
        """The body into m in k. Each end is None (open, where it meets another part), 0 (flat) or a point that far out."""
        rings = [self.ring(*s) for s in self.stations]
        n = self.n
        for a, b in zip(rings, rings[1:]):
            for i in range(n):
                j = (i + 1) % n
                q = [a[i], a[j], b[j], b[i]]
                mid = sum(q) / 4
                poly(m, q, k, V((mid[0] - self.cx, mid[1] - self.cy, 0.0)))
        for ring, end, d in ((rings[0], ends[0], -1), (rings[-1], ends[1], 1)):
            if end == 0.0:
                poly(m, ring, k, (0, 0, d))
            elif end is not None:
                tip = V((self.cx, self.cy, ring[0][2] + d * end))
                for i in range(n):
                    a, b = ring[i], ring[(i + 1) % n]
                    poly(m, [a, b, tip], k, V(((a[0] + b[0]) / 2 - self.cx, (a[1] + b[1]) / 2 - self.cy, d * end)))
        return m

    def top(self, x, z):
        """The drawn body's upper surface over (x, z), on its facets, so a seat's foot set under it shows no gap."""
        zs = [s[0] for s in self.stations]
        i = min(max(int(np.searchsorted(zs, z)) - 1, 0), len(zs) - 2)
        u = min(max((z - zs[i]) / (zs[i + 1] - zs[i]), 0.0), 1.0)
        ring = [a + (b - a) * u for a, b in zip(self.ring(*self.stations[i]), self.ring(*self.stations[i + 1]))]
        upper = sorted((p[0], p[1]) for p in ring[:self.n // 2 + 1])
        return float(np.interp(x, [p[0] for p in upper], [p[1] for p in upper]))


# ---- the envelope

class Hull:
    """An envelope of half-length L, half-beam RX and half-height RY round prof(z), the radius at z as a share
    of the greatest. sect holds the sections' ends, bow first; each section is lofted through rings + 1 rings
    (rings is one count, or one per section), a main frame on every sixth of them. canvas
    names the look of CANVAS paint() draws, and seams adds a ring between each two sections."""

    def __init__(self, L, RX, RY, sect, prof, sides=36, rings=12, canvas="strips", seams=False):
        self.L, self.RX, self.RY, self.sect, self.prof, self.sides, self.rings = L, RX, RY, sect, prof, sides, rings
        self.canvas, self.seams = canvas, seams

    def hull(self, th, z, s=1.0, off=0.0):
        k = self.prof(z) * s
        return V(((self.RX * k + off) * math.cos(th), (self.RY * k + off) * math.sin(th), z))

    def normal(self, side, y, z):
        """The envelope's outward normal on flank side at height y and station z."""
        k, x = self.prof(z), flank(self, side, y, z, 1.0)
        d = V((x / (self.RX * k) ** 2, y / (self.RY * k) ** 2, (self.prof(z - 0.1) - self.prof(z + 0.1)) / (0.2 * k)))
        return d / np.linalg.norm(d)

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


RUDDER_GAP = 0.25    # the hairline slot along the chord between a fin and its rudder, and at the rudder's ends
RUDDER_THIN = 0.4    # the rudder's thickness at its hinge as a share of the fin's there, so the fin's end stands as a lit step
RUDDER_SHARE = 0.5   # the most of a fin's chord its rudder takes
RUDDER_MIN = 1.5     # the narrowest rudder chord drawn
STRAP = 2.2          # how far a hinge strap reaches each way over the slot


def fin(m, spec, k, coarse=False, sec=SECTION, hinge=0.0, start=0.0, line=None):
    """One fin lofted through its stations on a symmetric section, flat over its middle, closed at both ends.
    spec is (origin, span axis, thickness axis, stations), a station (span, leading z, trailing z, thickness).
    hinge builds a rudder of up to that chord along the trailing edge, over the stations broad enough and from start
    (a share of the span) out: a thinner surface tapering to the trailing edge, a tone darker than the fin, set off by a hairline slot and a step on every side.
    Its hinge is one straight line, whatever the trailing edge does, since a surface turns about nothing else: through
    line's two (span, z) points and over their span, or without line through the chord's places at the rudder's two ends."""
    o, d, p, stations = spec
    if coarse:
        sec = [(0.0, 0.0), (0.3, 1.0), (1.0, 0.0)]
        stations = [stations[0], stations[len(stations) // 2], stations[-1]]
    thick = lambda c: float(np.interp(c, [c0 for c0, _ in sec], [w0 for _, w0 in sec]))
    # The rudder and the slot's faces take the canvas one tone darker, so they read as a panel and still take the paint.
    shade = TP if k == CV else k

    def loop(station, pts, ends, shift=0.0):
        """A station's outline over pts (chord share, thickness share), the face side and back along the other;
        ends says whether the first and last points are on the chord line, shared by both sides."""
        h, le, te, t = station
        at = lambda c, w, sign: o + d * (h + shift) + p * (sign * t / 2 * w) + V((0.0, 0.0, le + (te - le) * c))
        back = pts[len(pts) - 1 - ends[1]:ends[0] - 1 if ends[0] else None:-1]
        return [at(c, w, 1) for c, w in pts] + [at(c, w, -1) for c, w in back]

    def loft(loops, kind, shaded=(), caps=(k, k)):
        for a, b in zip(loops, loops[1:]):
            mid = (sum(a) + sum(b)) / (len(a) + len(b))
            for i in range(len(a)):
                j = (i + 1) % len(a)
                q = [a[i], a[j], b[j], b[i]]
                poly(m, q, shade if i in shaded else kind, sum(q) / 4 - mid)
        for lp, cap, out in ((loops[0], caps[0], -d), (loops[-1], caps[1], d)):
            if cap is not None:
                poly(m, lp, cap, out)

    # Where the rudder may stand: broad enough, out from start, and short of the root so its inboard end shows.
    ok = [hinge and not coarse and n > 0 and h >= start * stations[-1][0] and min(hinge, RUDDER_SHARE * (te - le)) >= RUDDER_MIN
          and (line is None or line[0][0] - 1e-6 <= h <= line[1][0] + 1e-6) for n, (h, le, te, t) in enumerate(stations)]
    run, best = [], []
    for i, good in enumerate(ok):
        run = run + [i] if good else []
        best = run if len(run) > len(best) else best
    if len(best) < 2:
        loft([loop(s, sec, (1, 1)) for s in stations], k)
        return
    i0, i1 = best[0], best[-1]
    if line is None:
        line = [(h, te - min(hinge, RUDDER_SHARE * (te - le))) for h, le, te, t in (stations[i0], stations[i1])]
    cuts = {i: (float(np.interp(h, *zip(*line))) - le) / (te - le) for i, (h, le, te, t) in enumerate(stations) if i0 <= i <= i1}
    # The fin outside the rudder's span, its end faces toward the rudder lit as the frame round the panel.
    if i0 > 0:
        loft([loop(s, sec, (1, 1)) for s in stations[:i0 + 1]], k)
    if i1 < len(stations) - 1:
        loft([loop(s, sec, (1, 1)) for s in stations[i1:]], k)
    fixed, rudder, web = [], [], []
    for n, s in enumerate(stations[i0:i1 + 1]):
        ch = cuts[i0 + n]
        cf = ch - RUDDER_GAP / (s[2] - s[1])
        fixed.append(loop(s, [(c, thick(c)) for c in (0.0, 0.04, 0.12)] + [(cf, thick(cf))], (1, 0)))
        w = RUDDER_THIN * thick(ch)
        shift = RUDDER_GAP if n == 0 and i0 > 0 else -RUDDER_GAP if n == i1 - i0 and i1 < len(stations) - 1 else 0.0
        rudder.append(loop(s, [(ch, w), (ch + 0.4 * (1.0 - ch), 0.55 * w), (1.0, 0.0)], (0, 1), shift))
        web.append([loop(s, [(c, 0.0)], (0, 0))[0] for c in (cf, ch)])
        if shift:
            # The slot at the rudder's end gets its web too, across the rudder's chord.
            end = [loop(s, [(c, 0.0)], (0, 0), sh)[0] for sh in (0.0, shift) for c in (ch, 1.0)]
            for sign in (1, -1):
                poly(m, [end[0], end[1], end[3], end[2]], shade, p * sign)
    loft(fixed, k, caps=(k if i0 == 0 else None, k if i1 == len(stations) - 1 else None))
    loft(rudder, shade, caps=(shade, shade))
    # Two hinge straps across the slot on each face.
    (h0, z0), (h1, z1) = line
    for u in (0.25, 0.75):
        c, w = o + d * (h0 + (h1 - h0) * u) + V((0.0, 0.0, z0 + (z1 - z0) * u)), 0.5 * stations[i0][3] + 0.12
        for sign in (1, -1):
            beam(m, c + p * (sign * w) - V((0.0, 0.0, STRAP)), c + p * (sign * w) + V((0.0, 0.0, STRAP)), ST, 0.5)
    # A web down the slot's middle, so the slot reads as shade and never as sky.
    for a, b in zip(web, web[1:]):
        for sign in (1, -1):
            poly(m, [a[0], a[1], b[1], b[0]], shade, p * sign)


# The fin forms are drawn for the cargo zeppelin's hull (half-length 333, half-height 49); sz scales their z and
# sr their span to another hull. Each is 1.0 at the kit's own size, which leaves the cargo zeppelin's fins exact.
FIN = 0.75          # the H tail at three quarters of its first size, about the stern
FIN_SPAN = 86.0 * FIN
TIP = 48.0          # a cross tail's fins stop under the envelope's greatest radius, RY
RUDDER = 18.0       # the rudder's chord where the fin is broad enough
# A form whose rudder would run under the cross tails' fin logo starts it this share of the span out, past the logo.
RUDDER_FROM = {"fins_swept": 0.7}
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
    "fins_fish": lambda f, e: tuple(float(np.interp(f, *zip(*edge))) for edge in FISH),   # a fish tail: crescent lobes swept to tips past the stern
    "fins_tri_y": lambda f, e: tuple(float(np.interp(f, *zip(*edge))) for edge in TRI_Y),   # swept blades, the tip past the stern
    "fins_star": lambda f, e: (float(np.interp(f, (0.0, 0.5, 1.0), (190.0, 190.0, 352.0))), 362.0),  # long raked vanes past the stern
    "fins_notch": lambda f, e: (195.0 + 82.0 * f, 342.0 + 84.0 * abs(f - 0.5)),    # each trailing edge notched to two points past the stern
    "fins_box": lambda f, e: (264.0 + 100.0 * max(0.0, f - 0.72), 378.0),          # square slabs far past the stern, the outer corner cut
    "fins_vane": lambda f, e: (176.0 - 56.0 * f, 296.0 + 48.0 * f),       # a level top from the stern's shoulder, the trailing edge raked out past the stern
    "fins_round": lambda f, e: (232.0, 306.0 + 24.0 * e),                 # an upright leading edge, the trailing edge one round curve
    "fins_flare": lambda f, e: tuple(float(np.interp(f, *zip(*edge))) for edge in FLARE),   # a round shoulder, then nearly level to a sharp tip past the stern
}
# fins_tri_y's leading and trailing edges, each (span share, z) through the original's fin outline: a root swept steeply
# off the hull, a shallower middle, and the tip raked back past the stern. The leading edge's first point is inside the hull.
TRI_Y = (((0.0, 240.0), (0.48, 282.2), (0.6, 306.0), (0.86, 317.3), (0.92, 321.8), (0.978, 331.1), (1.0, 339.9)),
         ((0.0, 336.0), (0.176, 335.8), (0.419, 327.0), (0.844, 333.1), (1.0, 339.9)))
# fins_flare's edges the same way, through the journal's pictures of the Stratoliner: a leading edge steep off the hull,
# round over a shoulder and hollow from there to the tip, and a hollow trailing edge.
FLARE = (((0.0, 212.0), (0.5, 221.0), (0.62, 226.5), (0.72, 234.5), (0.8, 245.0), (0.86, 258.5), (0.895, 274.0), (0.92, 292.0), (0.95, 310.0), (0.975, 320.5), (1.0, 330.0)),
         ((0.0, 303.0), (0.25, 305.5), (0.4, 308.0), (0.55, 311.0), (0.73, 316.0), (0.9, 323.5), (1.0, 331.0)))
# fins_fish's edges the same way, through the journal's drawing of the Imperial's upper fin: a toe run forward along the
# hull, a full leading edge and a hollow trailing edge.
FISH = (((0.0, 262.0), (0.2, 270.0), (0.26, 278.0), (0.32, 284.5), (0.42, 290.5), (0.52, 295.5), (0.65, 301.0), (0.77, 307.0), (0.87, 314.0), (0.95, 324.0), (0.985, 332.5), (1.0, 341.0)),
        ((0.0, 324.5), (0.13, 324.5), (0.3, 322.3), (0.42, 322.6), (0.57, 324.7), (0.7, 328.6), (0.8, 332.6), (0.9, 337.4), (1.0, 342.5)))
# The rudder's hinge where a form's trailing edge is bowed: its inner and outer end as (span share, z).
HINGES = {"fins_round": ((0.2, 305.0), (0.92, 305.0)), "fins_fish": ((0.36, 308.5), (0.9, 323.5)), "fins_tri_y": ((0.54, 310.5), (0.86, 325.0)), "fins_notch": ((0.15, 322.0), (0.95, 322.0)), "fins_flare": ((0.42, 293.0), (0.86, 305.0))}
# A fin form's span shares where it is drawn through more stations than the cross tails' seven.
STATIONS = {"fins_tri_y": (0.05, 0.3, 0.48, 0.54, 0.6, 0.7, 0.8, 0.86, 0.92, 0.95, 0.978, 0.99, 0.998),
            "fins_flare": (0.05, 0.25, 0.42, 0.5, 0.56, 0.62, 0.67, 0.72, 0.76, 0.8, 0.83, 0.86, 0.895, 0.92, 0.95, 0.975, 0.998),
            "fins_notch": (0.05, 0.15, 0.3, 0.42, 0.5, 0.58, 0.7, 0.85, 0.95, 0.995),
            "fins_fish": (0.05, 0.2, 0.26, 0.32, 0.36, 0.42, 0.52, 0.65, 0.77, 0.84, 0.9, 0.95, 0.985, 0.998)}
SPANS = {"fins_round": 50.0, "fins_raked": 86.0, "fins_fish": 74.5, "fins_tri_y": 102.0, "fins_star": 81.0, "fins_notch": 50.0, "fins_box": 64.0, "fins_flare": 50.0}   # a cross tail's span where it is not TIP
WIDE = {"fins_flare": 1.4}   # a cross tail's tailplanes' span as a share of its upright fins'
# A tail of other than four fins: its fins' directions round the hull, degrees from starboard toward the spine. fins_tri_y
# is an inverted Y, one fin under the keel and two raised 30 degrees off the waist; fins_star five vanes 72 degrees apart,
# one on the spine.
ARMS = {"fins_tri_y": (-90.0, 30.0, 150.0), "fins_star": (90.0, 18.0, -54.0, -126.0, 162.0)}
FORMS = list(TAILS) + ["fins_h"]


def fin_reach(kind, d):
    """The span of a tail's fin that stands out along d."""
    return SPANS.get(kind, TIP) * (WIDE.get(kind, 1.0) if abs(d[0]) > 0.99 else 1.0)


def edge_distance(out, z, stations):
    """How far points out along a fin's span, at z, lie from its leading edge, the line through its stations."""
    best = np.full(np.shape(z), np.inf)
    for (h0, z0, *_), (h1, z1, *_) in zip(stations, stations[1:]):
        u = np.clip(((out - h0) * (h1 - h0) + (z - z0) * (z1 - z0)) / ((h1 - h0) ** 2 + (z1 - z0) ** 2), 0.0, 1.0)
        best = np.minimum(best, np.hypot(out - h0 - u * (h1 - h0), z - z0 - u * (z1 - z0)))
    return best


def fin_z(z, pivot=280.0):
    return pivot + (z - pivot) * FIN


def fin_specs(kind, sz=1.0, sr=1.0):
    """A tail's fins, each as (origin, span axis, thickness axis, stations of span, leading z, trailing z,
    thickness). A TAILS kind is four fins in a cross, or the fins ARMS gives it. "fins_h" is a tailplane each side
    with an end plate on its tip, which leaves the deck's approach over the stern clear."""
    specs = []
    if kind in TAILS:
        for phi in [math.radians(a) for a in ARMS[kind]] if kind in ARMS else [math.pi / 2 * q for q in range(4)]:
            d = V((math.cos(phi), math.sin(phi), 0.0))
            reach = fin_reach(kind, d)
            st = []
            for f in STATIONS.get(kind, (0.05, 0.3, 0.55, 0.75, 0.9, 0.97, 0.995)):
                e = math.sqrt(1.0 - f * f)
                le, te = TAILS[kind](f, e)
                st.append((reach * sr * f, le * sz, te * sz, 3.0 * min(1.0, e / 0.5) if kind == "fins" else 3.0))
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
            line = [(f * fin_reach(kind, spec[1]) * sr, z * sz) for f, z in HINGES[kind]] if kind in HINGES else None
            fin(m, spec, CV, sec=SLAB, hinge=RUDDER * sz, start=RUDDER_FROM.get(kind, 0.0), line=line)
        else:
            fin(m, spec, CV)
    return m


# A fin form whose rudder reaches forward past the cross tails' logo place takes its logo further forward, at this z.
LOGO_Z = {"fins_low": 275.0, "fins": 290.0, "fins_flare": 283.0}


def logo_fin(side, kind, sz=1.0, sr=1.0, form=None):
    """A logo square over the flat of a fin's section, ahead of its rudder: a cross tail's upper fin ("cross"), the
    inverted Y's lower fin ("y"), or the H tail's end plate ("h")."""
    x, y, z = {"cross": (1.9, 33.0 * sr, LOGO_Z.get(form, 293.4) * sz), "y": (1.9, -51.0 * sr, 303.0 * sz)}.get(kind, (FIN_SPAN * sr + 1.5, 0.0, 290.0 * sz))
    half = (9.0 if kind == "h" else 8.0) * min(sz, sr)       # inside the flat every cross tail shares
    if form == "fins_flare":
        y, half = 27.0 * sr, 7.0 * min(sz, sr)               # under the shoulder's band
    if form == "fins_fish":
        z, half = 301.5 * sz, 5.8 * min(sz, sr)              # the crescent is narrower, between its leading edge and its hinge
    return logo_square(side, x, y, z, half)


# ---- the engines: a pusher nacelle on an outrigger off the flank, its middle at at

ENG_HALF = 9.0
ENG_OUT = 14.0      # a nacelle's middle out from the flank, as drawn
# An engine's size: its nacelle's width, its length, and its propeller and outrigger, as shares of the sizes the functions
# below draw. The large one is the length of the Pandora's, 15.5 m, and the medium one of the original's plain nacelle,
# 13 m by 3.8 m with a propeller of 9.6 m; the small one is the journal's drawing of the Imperial's.
ENGINE_SIZES = {"large": (0.8, 0.8, 0.8), "medium": (0.48, 0.68, 0.68), "small": (0.36, 0.45, 0.45)}


def sized(m, at, f):
    """Mesh m, drawn round at, with its width and height at the share f[0] and its length at f[1]."""
    S = np.diag((f[0], f[0], f[1]))
    return K.moved(m, S, pivot=at)


def engine_name(side, n):
    return "%seng%d" % ("l" if side < 0 else "r", n + 1)


def nacelle(H, at, side, seat=False, size="large"):
    """An engine nacelle at at with its struts; with seat, its back rises aft into the deck a turret's seat stands in."""
    return put(nacelle_shell(at, seat, size), struts(H, at, side, size))


def struts(H, at, side, size="large"):
    """The struts a nacelle at at stands off the envelope on, with a walkway, for a hull that draws its own (legs() places the
    kit's)."""
    m = Mesh()
    outrigger(m, H, at, side, FS, FG, ENGINE_SIZES[size])
    return m


# A strut part as drawn: its length and its side. A mount stretches it to any length and section.
STRUT = (8.0, 0.6)
STRUTS = {"strut_steel": FS, "strut_girder": FG, "strut_plate": FP}


def laid(p, q, high, wide):
    """A strut part's frame and foot from p to q, high the way up and wide across, as beam() turns a timber."""
    p, d = V(p), V(q) - V(p)
    n = np.linalg.norm(d)
    x = d / n
    y = UP - x * np.dot(UP, x)
    y = y / np.linalg.norm(y) if np.linalg.norm(y) > 1e-6 else V((0.0, 0.0, 1.0))
    return np.column_stack((x * n / STRUT[0], y * high / STRUT[1], np.cross(x, y) * wide / STRUT[1])), p


def legs(H, at, side, size, design, top):
    """What holds an engine at at on the envelope, each (part, frame, foot): the struts with a walkway along them, or a
    shaft-driven propeller's legs and drive with the condensers over it, which climb the flank to top degrees."""
    f = ENGINE_SIZES[size]
    runs = shaft_legs(H, at, side, f) if design == "shaft" else outrigger_legs(H, at, side, f)
    return [(part, *laid(p, q, high, wide)) for part, p, q, high, wide in runs] + (condensers(H, at, side, f, top) if design == "shaft" else [])


def nacelle_shell(at, seat=False, size="large", design="barrel"):
    """A nacelle of a design (ENGINES) at at without its struts, sized: the part a class's engine mount takes. With seat
    its back is nacelle_body's and holds the turret's seat (deck_seat)."""
    m = sized(drawn_shell(at, seat, design), at, ENGINE_SIZES[size])
    return put(m, deck_seat(at, size)) if seat else m


def deck_seat(at, size):
    """The seat a turret stands in on the deck of the nacelle at at, at the nacelle's width."""
    m, w = Mesh(), ENGINE_SIZES[size][0]
    turret_seat(m, V(at) + V(ENGINE_SEAT), foot=nacelle_body(at).top, r=DECK_SEAT, k=FS)
    return sized(m, at, (w, w))


def drawn_shell(at, seat, design):
    """nacelle_shell before its size, whose faces keep their numbers."""
    m = Mesh()
    ENGINES[design](m, *at, seat)
    if seat:
        nacelle_body(at).mesh(m, FS, ends=(None, 0.0))
    return m


def barrel_engine(m, x, y, z, seat):
    """A round cowl with exhaust stubs along its back and a radiator slung under it."""
    tube(m, x, y, z - ENG_HALF - 1.6, z - ENG_HALF, 2.2, 4.0, FP, 12, cap0=DK)
    tube(m, x, y, z - ENG_HALF, z - 2.0, 4.0, 4.3, FP, 12)
    if not seat:
        tube(m, x, y, z - 2.0, z + 5.0, 4.3, 3.4, FS, 12)
        tube(m, x, y, z + 5.0, z + ENG_HALF, 3.4, 1.6, FS, 12, cap1=FS)
    for i in range(6):
        # Cowl bands and the exhaust stubs along the top.
        beam(m, (x - 1.2, y + 3.5, z - 7.0 + i * 1.3), (x - 2.4, y + 5.0, z - 6.4 + i * 1.3), CA, 0.35)
        beam(m, (x + 1.2, y + 3.5, z - 7.0 + i * 1.3), (x + 2.4, y + 5.0, z - 6.4 + i * 1.3), CA, 0.35)
    box(m, x - 1.6, x + 1.6, y - 6.4, y - 3.2, z - 8.0, z - 2.0, FS, bottom=True)  # the radiator
    K.face_on(m, (x, y - 5.2, z - 8.0), (0, 0, -1), -1.4, 1.4, -1.0, 1.0, DK, lift=0.03)


def bore(m, x, y, z0, z1, r0, r1, k, n=12):
    """The inside of a frustum along Z about (x, y), seen from its axis."""
    a, b = ([V((x + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n), z)) for i in range(n)] for r, z in ((r0, z0), (r1, z1)))
    for i in range(n):
        j = (i + 1) % n
        poly(m, [a[i], a[j], b[j], b[i]], k, V((x, y, z0)) - (a[i] + a[j]) / 2)


def on_shell(m, x, y, z, r, deg, w, h, k, n=12):
    """A patch w along Z and h round on the facet at deg of a round shell of radius r and n sides about (x, y)."""
    a = math.radians(deg)
    out, flat = V((math.cos(a), math.sin(a), 0.0)), r * math.cos(math.pi / n)
    c, u, v = V((x, y, z)) + out * (flat + 0.05), V((0.0, 0.0, w / 2)), V((-math.sin(a), math.cos(a), 0.0)) * h / 2
    poly(m, [c - u - v, c + u - v, c + u + v, c - u + v], k, out)


def egg_engine(m, x, y, z, seat):
    """After the Hindenburg's cars: one smooth egg of plate, its intake shuttered in the nose, a row of ports and a door
    along each side and the exhausts swept aft under it."""
    stations = [(-10.6, 1.75), (-10.1, 2.55), (-8.9, 3.3), (-7.0, 3.9), (-4.6, 4.25), (-2.0, 4.3)]
    if not seat:
        stations += [(0.5, 4.2), (3.0, 3.8), (5.4, 3.1), (7.4, 2.3), (ENG_HALF, 1.4)]
    Body(x, y, [(z + a, r, r, 2.0) for a, r in stations]).mesh(m, FP, ends=(None, None if seat else 0.0))
    tube(m, x, y, z - 10.9, z - 10.6, 1.95, 1.95, FS, 12)
    bore(m, x, y, z - 10.9, z - 9.9, 1.75, 1.6, DK)
    poly(m, [V((x + 1.65 * math.cos(2 * math.pi * i / 12), y + 1.65 * math.sin(2 * math.pi * i / 12), z - 9.95)) for i in range(12)], DK, (0, 0, -1))
    for h in (-0.9, 0.0, 0.9):
        w = math.sqrt(1.7 ** 2 - h ** 2)
        beam(m, (x - w, y + h, z - 10.6), (x + w, y + h, z - 10.6), FS, 0.3)
    for deg in (15.0, 165.0):
        for a, r in ((-6.6, 4.0), (-4.8, 4.24), (-3.0, 4.28)):
            on_shell(m, x, y, z + a, r, deg, 1.0, 1.1, GL)
    for deg in (-15.0, 195.0):
        on_shell(m, x, y, z - 3.4, 4.28, deg, 1.9, 1.9, FS)
    for side in (-1, 1):
        beam(m, (x + side * 2.4, y - 3.6, z - 5.0), (x + side * 2.2, y - 3.9, z + 2.5), CA, 0.6)


def radial_engine(m, x, y, z, seat):
    """An aeroplane maker's: a radial engine's cylinders bare in the mouth of a ring cowl, a slim steel body behind it, a
    chin scoop and two exhaust pipes down its flanks."""
    tube(m, x, y, z - ENG_HALF - 1.6, z - 9.8, 3.7, 4.4, FP, 12)
    tube(m, x, y, z - 9.8, z - 6.4, 4.4, 4.5, FP, 12)
    tube(m, x, y, z - 6.4, z - 5.6, 4.5, 4.05, FS, 12)
    bore(m, x, y, z - ENG_HALF - 1.6, z - 8.6, 3.7, 3.7, DK)
    poly(m, [V((x + 3.72 * math.cos(2 * math.pi * i / 12), y + 3.72 * math.sin(2 * math.pi * i / 12), z - 8.6)) for i in range(12)], DK, (0, 0, -1))
    tube(m, x, y, z - 10.4, z - 9.0, 0.6, 1.35, FS, 9, cap0=FS)
    for i in range(9):
        a = 2 * math.pi * i / 9 + math.pi / 2
        c, s = math.cos(a), math.sin(a)
        beam(m, (x + 1.1 * c, y + 1.1 * s, z - 9.4), (x + 3.4 * c, y + 3.4 * s, z - 9.4), FG, 0.95)
        beam(m, (x + 0.9 * c, y + 0.9 * s, z - 10.0), (x + 3.2 * c, y + 3.2 * s, z - 9.9), CA, 0.16)
    tube(m, x, y, z - 6.4, z - 2.0, 3.75, 4.3 if seat else 3.75, FS, 12)
    if not seat:
        tube(m, x, y, z - 2.0, z + 4.0, 3.75, 3.1, FS, 12)
        tube(m, x, y, z + 4.0, z + ENG_HALF, 3.1, 1.5, FS, 12, cap1=FS)
    box(m, x - 1.3, x + 1.3, y - 5.7, y - 3.2, z - 8.2, z - 3.2, FP, bottom=True)
    K.face_on(m, (x, y - 4.9, z - 8.2), (0, 0, -1), -1.1, 1.1, -0.6, 0.6, DK, lift=0.03)
    for side in (-1, 1):
        beam(m, (x + side * 3.5, y - 2.6, z - 6.2), (x + side * 3.3, y - 2.9, z + 1.5), CA, 0.75)


def tandem_engine(m, x, y, z, seat):
    """After the R100's cars: a boat-shaped car with a flat roof and two engines back to back in it, a propeller at each
    end, windows along its sides, two exhaust stacks through the roof and the radiator under its keel."""
    Body(x, y, [(z - ENG_HALF, 1.6, 1.6, 2.0, 1.6), (z - 7.4, 3.1, 2.7, 3.0, 2.9), (z - 5.2, 3.9, 3.2, 4.0, 3.7), (z, 3.9, 3.2, 4.0, 3.7),
                (z + 5.2, 3.9, 3.2, 4.0, 3.7), (z + 7.4, 3.1, 2.7, 3.0, 2.9), (z + ENG_HALF, 1.6, 1.6, 2.0, 1.6)], n=16).mesh(m, FP)
    for side in (-1, 1):
        for i in range(5):
            K.face_on(m, (x + side * 3.9, y + 1.25, z - 4.0 + 2.0 * i), (side, 0, 0), -0.7, 0.7, -0.65, 0.65, GL, lift=0.04)
        box(m, *sorted((x + side * 3.75, x + side * 4.05)), y - 0.25, y + 0.1, z - 5.2, z + 5.2, FS, bottom=True)
    for s in (-1, 1):
        beam(m, (x, y + 2.8, z + s * 3.0), (x, y + 5.2, z + s * 3.0 + 0.8), CA, 0.9)
        beam(m, (x, y + 5.2, z + s * 3.0 + 0.8), (x, y + 5.5, z + s * 3.0 + 2.2), CA, 0.8)
    box(m, x - 1.6, x + 1.6, y - 6.2, y - 3.4, z - 2.6, z + 2.6, FS, bottom=True)
    for d in (-1, 1):
        K.face_on(m, (x, y - 4.9, z + d * 2.6), (0, 0, d), -1.4, 1.4, -1.0, 1.0, DK, lift=0.03)


# A shaft-driven propeller's gearbox stands this far aft of the pod's middle, at its hub, as drawn.
SHAFT_AT = 6.6


def shaft_engine(m, x, y, z, seat):
    """After the Akron's: the engine is inside the hull, and the propeller turns on a gearbox at its outrigger's end."""
    tube(m, x, y, z + 2.6, z + 4.6, 0.7, 2.1, FP, 10, cap0=FP)
    tube(m, x, y, z + 4.6, z + 7.4, 2.1, 2.2, FP, 10)
    tube(m, x, y, z + 7.4, z + ENG_HALF, 2.2, 1.5, FS, 10, cap1=FS)


# The engine designs, shape.engine. The first three have a deck a turret's seat can stand in.
ENGINES = {"barrel": barrel_engine, "egg": egg_engine, "radial": radial_engine, "tandem": tandem_engine, "shaft": shaft_engine}
DECKED = ("barrel", "egg", "radial")


def flank(H, side, h, z, s=0.985):
    """The envelope's flank at height h and station z, at the share s of its width."""
    return side * H.RX * H.prof(z) * s * math.sqrt(max(0.0, 1.0 - (h / (H.RY * H.prof(z))) ** 2))


def strut_runs(H, at, side, f=(1.0, 1.0, 1.0)):
    """The struts from the envelope to a pod at at as (foot, pod end, thickness): two from below, one from above. They
    meet the envelope a pod's reach under and over the pod, so they stand out from the flank and do not climb it."""
    x, y, z = at
    w, l, r = f
    edge = 0.94 * H.RY * H.prof(z)
    y0, yu = max(y - ENG_OUT * r, -edge), min(y + 0.8 * ENG_OUT * r, edge)
    feet = [(flank(H, side, y0, z + s * 5.0 * l), y0, z + s * 5.0 * l) for s in (-1, 1)]
    pod = [(x - side * 3.0 * w, y, z + s * 4.0 * l) for s in (-1, 1)]
    upper = ((flank(H, side, yu, z), yu, z), (x - side * 1.0 * w, y + 3.0 * w, z), 0.6 * r)   # ends inside the pod
    return [(a, b, 0.8 * r) for a, b in zip(feet, pod)] + [upper]


def outrigger_legs(H, at, side, f=(1.0, 1.0, 1.0)):
    """A pod's struts, and a walkway along the lower pair, each (strut part, from, to, height, width)."""
    runs, r = strut_runs(H, at, side, f), f[2]
    walk = lattice_runs([a for a, _, _ in runs[:2]], [b for _, b, _ in runs[:2]], 6, t=0.2 * r, lace=0.2 * r)
    return [("strut_steel", a, b, t, t) for a, b, t in runs] + [("strut_girder", a, b, t, t) for a, b, t in walk]


def outrigger(m, H, at, side, k, lace, f=(1.0, 1.0, 1.0)):
    """outrigger_legs() drawn into m, its struts of k and its walkway of lace."""
    for part, a, b, t, _ in outrigger_legs(H, at, side, f):
        beam(m, a, b, k if part == "strut_steel" else lace, t)


def shaft_legs(H, at, side, f):
    """A shaft-driven propeller's outrigger, each (strut part, from, to, height, width): a pyramid of four legs, the drive
    shaft in its fairing along its axis and the plate it leaves the hull through."""
    x, y, z = at
    _, l, r = f
    zg, edge = z + SHAFT_AT * l, 0.94 * H.RY * H.prof(z)
    root, out = flank(H, side, y, zg), []
    for dy in (-1, 1):
        h = max(-edge, min(edge, y + dy * 0.55 * ENG_OUT * r))
        out += [("strut_steel", (flank(H, side, h, zg + dz * 6.0 * l), h, zg + dz * 6.0 * l), (x, y + dy * 0.5 * r, zg + dz * 1.2 * l), 0.5 * r, 0.5 * r)
                for dz in (-1, 1)]
    return out + [("strut_plate", (root, y, zg), (x, y, zg), 1.3 * r, 1.3 * r),
                  ("strut_steel", (root - side * 0.8 * r, y, zg), (root + side * 1.6 * r, y, zg), 3.2 * r, 4.8 * l)]


# The water condensers up the flank over a shaft-driven propeller, metres: a panel's width along the hull and height, the
# gap to the next, how far they stand off the canvas and how far over the shaft the first one starts.
CONDENSER = (2.6, 2.6, 0.45, 0.35, 3.0)


def condensers(H, at, side, f, top):
    """The condenser panels up the flank from a shaft-driven propeller's root to top degrees over the waist, each
    ("condenser", frame, foot)."""
    _, y, z = at
    w, h, gap, _, start = CONDENSER
    zg, k, out = z + SHAFT_AT * f[1], H.prof(z), []
    th = math.asin(max(-1.0, min(1.0, (y + start) / (H.RY * k))))
    while th + h / (H.RY * k) <= math.radians(top):
        a, b = (V(H.hull(t if side > 0 else math.pi - t, zg)) for t in (th, th + h / (H.RY * k)))
        up = (b - a) / np.linalg.norm(b - a)
        along = V(H.hull(th if side > 0 else math.pi - th, zg - side * w / 2)) - V(H.hull(th if side > 0 else math.pi - th, zg + side * w / 2))
        face = np.cross(along, up)
        face /= np.linalg.norm(face)
        out.append(("condenser", np.column_stack((np.cross(up, face), up, face)), (a + b) / 2))
        th += (h + gap) / (H.RY * k)
    return out


def condenser(m):
    """One dark ribbed panel into m about its foot on the canvas, facing +Z, its height up +Y."""
    w, h, _, off, _ = CONDENSER
    corners = ((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2))
    foot, face = ([V((x, y, z)) for x, y in corners] for z in (-0.1, off))
    poly(m, face, DK, V((0.0, 0.0, 1.0)))
    for i in range(4):
        j = (i + 1) % 4
        poly(m, [foot[i], foot[j], face[j], face[i]], FS, (face[i] + face[j]) / 2 - V((0.0, 0.0, off)))
    for u in (1 / 3, 2 / 3):
        beam(m, face[0] + (face[3] - face[0]) * u, face[1] + (face[2] - face[1]) * u, FS, 0.14)


# A turret on an engine stands this far over, and aft of, the nacelle's middle; the nacelle's back rises into a deck round it.
ENGINE_SEAT = (0.0, 3.3, 4.5)


def nacelle_body(at):
    """A seated nacelle from its widest ring aft: the back rises from the round cowl into a flat deck, wider than the cowl
    so the turret's collar does not overhang it, which lies DECK_SHOW under the turret's pivot, and falls away under the
    seat's back to the propeller's hub."""
    x, y, z = at
    top = ENGINE_SEAT[1] + TURRET_AT - DECK_SHOW
    return Body(x, y, [(z - 2.0, 4.3, 4.3, 2.0), (z + 0.5, 4.75, top - 0.15, 3.5), (z + 1.2, 4.95, top, 6.0), (z + 4.5, 4.85, top, 6.0),
                       (z + 6.6, 4.4, top - 0.35, 4.0), (z + 8.1, 3.3, 3.5, 2.8), (z + ENG_HALF, 1.6, 1.6, 2.0)])


# ---- the outrigger turret, after the Pandora's: a railed gangway from an engine's nacelle out to a small platform

OUTRIGGER_CLEAR = 1.0    # how far outside its engine's propeller disc a turret's line of fire passes, at its deepest inboard
OUTRIGGER_TURRET = 0.6   # its turret's size, a share of the kit's
OUTRIGGER_DECK = 2.7     # the platform's radius
OUTRIGGER_FLOOR = 0.8    # the platform's underside under its deck, where a ball turret hangs
BRACKET_RAILS = 1.05     # how far short of a bracket gangway's end its rails stop, inboard of the socket's foot
# A bracket gangway's last stretch about its ball's foot in the turret's frame: half its width, its top and its
# underside over the axis, and its end out from the foot. The gangway runs 0.4 m over the ball's axis.
BRACKET_DECK = (1.33, 0.67, 0.42, 1.4)
NACELLE_SIDE = 3.6       # a gangway's inboard end, at its nacelle's doorway, out from the nacelle's middle per unit of width


def outrigger_out(size, pivot, inboard):
    """The platform's middle out from its nacelle's middle, on an engine of size: just far enough that guns pivoting pivot
    further out, firing at most inboard degrees in from dead astern, pass OUTRIGGER_CLEAR outside the propeller's disc
    in its plane, and no nearer than leaves the platform clear of the nacelle's side."""
    aft = hub((0.0, 0.0, 0.0), size)[2]
    return max(disc(size) + OUTRIGGER_CLEAR + aft * math.tan(math.radians(inboard)) - pivot, NACELLE_SIDE * ENGINE_SIZES[size][0] + OUTRIGGER_DECK)


# A gangway's keel under its deck, each (shares of the way out, depths): an outrigger's, deep at its nacelle, and a boom's,
# after the original's side turrets': a slim girder out to a king post, whose stays hold it, and a truss on from there.
WALK_KEEL = ((0.0, 1.0), (2.2, 0.3))
BOOM_KEEL = ((0.0, 0.42, 0.6, 1.0), (0.6, 0.6, 2.4, 0.3))
STAY = 0.12        # a boom's stay, thick
STAY_FEET = 30.0   # degrees round the envelope from the boom's foot to its upper and lower stays' feet
STAY_SPREAD = 0.8  # how far fore and aft its level stays' feet stand, a share of its length


def walk_run(out, reach):
    """How far out a gangway runs: on to reach past its platform's middle at out, or to just inside the platform's rim."""
    return out + reach if reach else out - (OUTRIGGER_DECK - 0.3)


def boom_stays(H, foot, side, out):
    """The four stays of a boom whose gangway runs out metres from foot on flank side, each (from, to): the envelope over
    and under it, fore and aft of it, to its king post's head and heel."""
    x, y, z = foot
    k = H.prof(z)
    px, a0 = x + side * BOOM_KEEL[0][2] * out, math.asin(y / (H.RY * k))
    on = lambda a: (side * H.RX * k * math.cos(a0 + math.radians(a)), H.RY * k * math.sin(a0 + math.radians(a)), z)
    level = [(flank(H, side, y, z + s * STAY_SPREAD * out, 1.0), y, z + s * STAY_SPREAD * out) for s in (-1, 1)]
    return [(on(STAY_FEET), (px, y, z)), (on(-STAY_FEET), (px, y - BOOM_KEEL[1][2], z))] + [(p, (px, y - 0.1, z + s * 0.8)) for s, p in zip((-1, 1), level)]


def outrigger_walk(m, at, side, w, out, reach=None, keel=WALK_KEEL):
    """The gangway and the platform of an outrigger turret into m, off the nacelle at at of width share w on flank side,
    the platform's middle out from the nacelle's (outrigger_out). With reach the gangway runs on to reach out past the
    platform's middle and no platform stands; its rails stop BRACKET_RAILS short of its end, out of the reach of a ball's guns. keel is
    its truss under the deck."""
    x, y, z = at
    px = x + side * out
    a, b = x + side * NACELLE_SIDE * w, x + side * walk_run(out, reach)
    r = b - side * BRACKET_RAILS if reach else b
    lo = lambda t: y - float(np.interp(t, *keel))
    for q, k, o in (([(a, y, z - 0.8), (b, y, z - 0.8), (b, y, z + 0.8), (a, y, z + 0.8)], DE, UP), ([(a, y - 0.15, z - 0.8), (b, y - 0.15, z - 0.8), (b, y - 0.15, z + 0.8), (a, y - 0.15, z + 0.8)], FS, -UP)):
        poly(m, q, k, o)
    n = 7 if keel is WALK_KEEL else 13
    for s in (-0.8, 0.8):
        rail(m, (a, y, z + s), (r, y, z + s), FS, step=1.2)
        beam(m, (a, y - 0.1, z + s), (b, y - 0.1, z + s), FS, 0.16)
    # One keel truss under the deck's middle.
    for u, v in zip(keel[0], keel[0][1:]):
        beam(m, (a + (b - a) * u, lo(u), z), (a + (b - a) * v, lo(v), z), FS, 0.2)
        if u:
            beam(m, (a + (b - a) * u, lo(u), z), (a + (b - a) * u, y - 0.1, z), FS, 0.2)
    for i in range(n):
        u, v = i / n, (i + 1) / n
        for s in (-0.8, 0.8):
            beam(m, (a + (b - a) * u, lo(u), z), (a + (b - a) * v, y - 0.1, z + s), FS, 0.1)
    # The doorway in the nacelle's side the gangway starts at.
    K.obox(m, (x + side * 4.0 * w, y, z), (side, 0, 0), -0.65, 0.65, 0, 1.9, -2.0 * w, 0.35, PL)
    K.face_on(m, (x + side * 4.0 * w, y, z), (side, 0, 0), -0.45, 0.45, 0.0, 1.7, DK, lift=0.37)
    if reach:
        return
    A.frustum(m, px, z, 1.5, OUTRIGGER_DECK, y - OUTRIGGER_FLOOR, y, 12, FS, top=DE)
    poly(m, [(px + 1.5 * math.cos(math.pi * i / 6), y - OUTRIGGER_FLOOR, z + 1.5 * math.sin(math.pi * i / 6)) for i in range(12)], FS, -UP)


# ---- the gun pod: a nacelle's body with no engine, on the same outrigger, its back a deck for a turret

POD_HEIGHT = -0.6   # the pod's middle under the waist, a share of the half-height, below the engines' usual rows
POD_OUT = 14.0      # out from the flank, as an engine's nacelle
POD_SEAT = 3.1      # the turret's foot over the pod's middle
POD_HALF = 13.0     # the pod's half length, so its turret's collar stands well inside its back


def pod_body(at):
    x, y, z = at
    top = POD_SEAT + TURRET_AT - DECK_SHOW
    return Body(x, y, [(z - 12.5, 1.45, 1.45, 2.0), (z - 11.0, 3.5, 3.5, 2.0), (z - 8.7, 4.8, top, 2.5), (z - 6.1, 5.2, top - 0.3, 3.0),
                       (z - 4.9, 5.2, top, 6.0), (z + 4.9, 5.1, top, 6.0), (z + 6.7, 4.5, top - 0.4, 2.6), (z + 10.2, 2.8, 2.8, 2.0),
                       (z + POD_HALF, 0.9, 0.9, 2.0)], n=16)


def gun_pod(m, H, at, side):
    """A gun pod with its middle at at, off the flank side (+1 starboard), into m: plated, round-nosed, on an outrigger."""
    pod_body(at).mesh(m, PL, ends=(0.8, 1.0))
    x, y, z = at
    # A steel band round the pod ahead of the deck, so the plate does not read as one cast.
    Body(x, y, [(z - 7.4, 5.05, 4.25, 2.7), (z - 6.8, 5.25, 4.2, 2.9)], n=16).mesh(m, ST, ends=(None, None))
    outrigger(m, H, at, side, ST, GI)


# ---- the tail turret, hung as an outrigger's: a railed gangway aft along the axis from a doorway in a plated housing on the
# stern cone, out past the stern's point to a platform, or to a ball's bracket, as near as keeps its guns off the fins

TAIL_DECK = 0.4    # the gangway's deck over the hull's axis, so a ball's socket stands on the axis (BRACKET_DECK)
TAIL_DOOR = 2.3    # the housing's top over the deck; the doorway stands where the cone falls inside it
TAIL_CLEAR = 1.0   # how far the guns' sweep and the turret's body keep off the fins and their rudders
TAIL_SCAN = (0.25, 200.0)   # tail_platform's step aft past the stern's point and how far it looks before refusing


def tail_door(H):
    """Where the tail turret's doorway stands on the stern cone: (its z, its housing's forward end, buried in the cone)."""
    top = TAIL_DECK + TAIL_DOOR
    zs = np.arange(0.5 * H.L, H.L, TAIL_SCAN[0])
    skin = [H.RY * H.prof(z) for z in zs]
    door = next((z for z, r in zip(zs, skin) if r < top), H.L)
    # The housing reaches forward until it is buried 1 m in the cone, or 2 m where the cone is never that deep over it.
    back = max((z for z, r in zip(zs, skin) if r > top + 1.0 and z < door), default=door - 2.0)
    return float(door), float(back)


def surface_points(m, step):
    """Points over every face of m, no two neighbours further than step apart."""
    out = []
    for pts, _, _ in m.faces:
        a = V(pts[0])
        for b, c in zip(pts[1:-1], pts[2:]):
            b, c = V(b), V(c)
            n = max(1, int(math.ceil(max(np.linalg.norm(b - a), np.linalg.norm(c - a), np.linalg.norm(c - b)) / step)))
            i, j = np.array([(i, j) for i in range(n + 1) for j in range(n + 1 - i)]).T / n
            out.append(a + np.outer(i, b - a) + np.outer(j, c - a))
    return np.concatenate(out)


def tail_platform(H, fins, pivot, reach, body, cone):
    """The tail platform's middle z: the nearest a platform's radius past the stern's point where guns pivoting at pivot
    off the platform's middle, reaching reach round it within cone degrees of dead astern, and the turret's body, body
    round it, keep TAIL_CLEAR off every face of the fins."""
    pts = surface_points(fins, 0.5)
    # A fin point further ahead than the nearest station's reach can foul no station.
    pts = pts[pts[:, 2] > H.L + OUTRIGGER_DECK + pivot[2] - max(reach, body) - TAIL_CLEAR]
    for zp in np.arange(H.L + OUTRIGGER_DECK, H.L + TAIL_SCAN[1], TAIL_SCAN[0]):
        d = pts - (V(pivot) + V((0.0, 0.0, zp)))
        dist = np.linalg.norm(d, axis=1)
        ang = np.degrees(np.arccos(np.clip(d[:, 2] / np.maximum(dist, 1e-9), -1.0, 1.0)))
        if not np.any((dist < body + TAIL_CLEAR) | ((ang <= cone) & (dist < reach + TAIL_CLEAR))):
            return float(zp)
    raise SystemExit("zeppelin_kit.tail_platform: no station within %g m of the stern keeps the tail turret's guns off the fins" % TAIL_SCAN[1])


def tail_walk(m, door, back, zp, reach=None):
    """The tail turret's gangway into m, an outrigger's (outrigger_walk) turned to run aft along the axis from the doorway
    at door, in a plated housing reaching forward to back, to the platform's middle at zp, or with reach on to a bracket."""
    walk = Mesh()
    outrigger_walk(walk, (0.0, TAIL_DECK, 0.0), 1, 0.0, zp - door, reach)
    K.put(m, walk, rot(ry=-90.0), (0.0, 0.0, door))
    box(m, -1.0, 1.0, TAIL_DECK - 0.3, TAIL_DECK + TAIL_DOOR, back, door, PL, bottom=True)


def tail_collision(door, zp, reach=None):
    """The tail gangway's hull, as an outrigger's: its deck from the doorway to the platform's edge or the bracket's end."""
    return K.col_box(-1.0, 1.0, TAIL_DECK - 0.8, TAIL_DECK, door, zp + (reach if reach else OUTRIGGER_DECK))


BLADE = (0.55, 7.4)   # a propeller blade's half-width and its tip out from the hub, as drawn
BLADES = {"barrel": 3, "egg": 4, "radial": 3, "tandem": 2, "shaft": 3}   # a design's blades, the first straight up


def disc(size="large"):
    """The radius of an engine of size's propeller disc, out to its blades' outer corners."""
    return math.hypot(*BLADE) * ENGINE_SIZES[size][2]


def propeller(at, size="large", design="barrel"):
    """An engine's propeller on its hub, and a tandem's second one ahead of its nose."""
    m = Mesh()
    x, y, z = at
    zh = z + ENG_HALF
    tube(m, x, y, zh, zh + 1.8, 1.4, 0.2, FS, 8, cap0=FS, cap1=FS)
    n = BLADES[design]
    for i in range(n):
        b = Mesh()
        box(b, -BLADE[0], BLADE[0], 0.9, BLADE[1], -0.12, 0.12, FS, top=True, bottom=True)
        put(m, b, rot(rz=360.0 / n * i) @ rot(ry=18.0), (x, y, zh + 0.6))
    return both_ends(at_hub(m, at, size), at, design)


def at_hub(m, at, size):
    """What is drawn about the hub of a nacelle at at, at the propeller's size on the sized nacelle's hub."""
    drawn = V(at) + V((0.0, 0.0, ENG_HALF + 0.6))
    return K.moved(m, np.eye(3) * ENGINE_SIZES[size][2], V(hub(at, size)) - drawn, drawn)


def both_ends(m, at, design):
    """m, and on a tandem its twin turned round to the nacelle's other end."""
    if design == "tandem":
        put(m, K.moved(m, rot(ry=180.0), pivot=at))
    return m


def scorched(src, rng, share=0.3):
    """src burnt but standing: its metal scorched, char at share odds, its glass and dark openings as they were."""
    return A.recoloured(src, lambda k: k if k in (DK, GL) else CH if rng.uniform() < share else BURNT)


# Where the blast that kills an engine opens its cowling, by design, as drawn: the arcs of plate torn off, in degrees up
# from starboard, the stations their plates' middles lie between, and the fire's station. soot() blackens the wreck round it.
TEARS = {"barrel": (((0.0, 62.0), (118.0, 180.0)), (-9.0, -2.0), -5.5), "egg": (((30.0, 92.0), (120.0, 150.0)), (-9.0, -2.0), -5.5),
         "radial": (((0.0, 62.0), (118.0, 180.0)), (-10.7, -6.0), -8.0), "tandem": (((25.0, 80.0), (125.0, 155.0)), (-7.4, 0.0), -3.5),
         "shaft": (((36.0, 108.0), (144.0, 180.0)), (2.6, 7.4), 5.0)}


def torn(m, at, design):
    """The numbers of a drawn shell's faces that go with each plate TEARS tears off."""
    arcs, (z0, z1), _ = TEARS[design]
    out = [[] for _ in arcs]
    for i, (pts, _, k) in enumerate(m.faces):
        x, y, z = sum(pts) / len(pts) - V(at)
        for plate, (a, b) in zip(out, arcs):
            if k == FP and z0 < z < z1 and a < math.degrees(math.atan2(y, x)) < b:
                plate.append(i)
    return out


def loose_count(design):
    return (2 if design == "tandem" else 1) + len(TEARS[design][0])


def loose_parts(at, seat, size, design):
    """What an engine's death throws off, each as the piece it is of and its faces there: a propeller, or a torn plate."""
    aft = [sum(p[2] for p in pts) / len(pts) > at[2] for pts, _, _ in propeller(at, size, design).faces]
    ends = [[i for i, a in enumerate(aft) if a == end] for end in (True, False)]
    return [("prop", e) for e in ends if e] + [("shell", p) for p in torn(drawn_shell(at, seat, design), at, design)]


def engine_block(m, x, y, z0, z1):
    """An upright vee of cylinders on a crankcase, what an open cowling shows."""
    box(m, x - 1.0, x + 1.0, y - 1.9, y - 0.1, z0, z1, CA, top=True, bottom=True)
    n = int((z1 - z0) / 1.1)
    for s in (-1, 1):
        for i in range(n):
            z = z0 + (z1 - z0) * (i + 0.5) / n
            beam(m, (x + s * 0.5, y - 0.3, z), (x + s * 1.7, y + 1.6, z), FG, 0.8)
        beam(m, (x + s * 1.8, y + 1.75, z0), (x + s * 1.8, y + 1.75, z1), CA, 0.45)


def torn_open(shell, at, design, rng):
    """A drawn shell after the blast: the plates TEARS names gone, their edges bent out, the ribs and stringers they were
    riveted to and the engine bare behind them, the far side's inside dark, and the windows broken."""
    at, w = V(at), Mesh()
    x, y, z = at
    plates = torn(shell, at, design)
    gone = {i for plate in plates for i in plate}
    _, (z0, z1), fire = TEARS[design]
    normal = lambda pts: (lambda n: n / np.linalg.norm(n))(np.cross(pts[1] - pts[0], pts[2] - pts[0]))
    inner = lambda p: at + (p - at) * V((0.95, 0.95, 1.0))
    for i, (pts, uvs, k) in enumerate(shell.faces):
        if i in gone:
            continue
        n, mid = normal(pts), sum(pts) / len(pts)
        if k == GL:
            w.faces.append((pts, uvs, DK))
            j = int(rng.integers(len(pts)))
            poly(w, [p + n * 0.02 for p in (pts[j], pts[(j + 1) % len(pts)], (pts[(j + 2) % len(pts)] + mid) / 2)], GL, n)
            continue
        w.faces.append((pts, uvs, k))
        if k in (FP, FS) and abs(mid[2] - z - fire) < 7.5:
            poly(w, [p - n * 0.05 for p in pts], CH, -n)
    ribs, key = {}, lambda p, q: frozenset(tuple(np.round(v, 3)) for v in (p, q))
    for plate in plates:
        edges = {}
        for i in plate:
            pts = shell.faces[i][0]
            for p, q in zip(pts, pts[1:] + pts[:1]):
                edges.setdefault(key(p, q), []).append((p, q, sum(pts) / len(pts), normal(pts)))
            # A long plate had a rib under its middle too.
            fore, aft = (sorted(pts, key=lambda p: s * p[2])[:2] for s in (1, -1))
            if aft[0][2] - fore[0][2] > 3.0:
                p, q = ((a + min(aft, key=lambda b: np.linalg.norm((b - a)[:2]))) / 2 for a in fore)
                ribs[key(p, q)] = (p, q, 0.26)
        for e, at_edge in edges.items():
            p, q, mid, n = at_edge[0]
            ring = abs(p[2] - q[2]) < 1e-6
            if ring or rng.uniform() < 0.7:
                ribs[e] = (p, q, 0.26 if ring else 0.18)
            if len(at_edge) > 1:
                continue
            # The metal left along the tear stands out in tongues.
            along = (q - p) / np.linalg.norm(q - p)
            into = mid - (p + q) / 2
            into = into - along * np.dot(into, along)
            into, bits = into / np.linalg.norm(into), max(1, round(np.linalg.norm(q - p) / 1.3))
            for j in range(bits):
                if rng.uniform() < 0.75:
                    a, b = p + (q - p) * j / bits, p + (q - p) * (j + 1) / bits
                    tongue = [a, b, (a + b) / 2 + into * rng.uniform(0.3, 1.1) + n * rng.uniform(0.2, 1.1)]
                    poly(w, tongue, BURNT, n)
                    poly(w, tongue, CH, -n)
    for p, q, t in ribs.values():
        beam(w, inner(p), inner(q), BURNT, t)
    if design == "radial":
        tube(w, x, y, z - 9.0, z - 5.6, 1.7, 1.9, FG, 9)
    elif design == "shaft":
        tube(w, x, y, z + 3.6, z + 4.4, 1.6, 1.6, CA, 10, cap0=FG, cap1=FG)
        tube(w, x, y, z + 5.0, z + 5.8, 1.1, 1.1, CA, 10, cap0=FG, cap1=FG)
    else:
        engine_block(w, x, y, z + z0 + 0.8, z + z1 - 0.4)
    return w


def shell_wreck(at, rng, seat=False, size="large", design="barrel"):
    """A nacelle's wreck without its struts: the cowling torn open, a bare shaft where the propeller was. It keeps its paint,
    which soot() blackens round the fire."""
    m = sized(torn_open(drawn_shell(at, seat, design), at, design, rng), at, ENGINE_SIZES[size])
    x, y, z = at
    shaft = Mesh()
    tube(shaft, x, y, z + ENG_HALF - 0.4, z + ENG_HALF + 0.9, 0.5, 0.35, FG, 6, cap1=CA)
    put(m, both_ends(at_hub(shaft, at, size), at, design))
    return put(m, scorched(deck_seat(at, size), rng)) if seat else m


def hub(at, size="large"):
    """The propeller's hub empty."""
    return tuple(at + V((0.0, 0.0, (ENG_HALF + 0.6) * ENGINE_SIZES[size][1])))


def stand_in_runs(H, at, side, size="large", design="barrel"):
    """An engine at at in the mid stand-in, its nacelle's box and one strut, each (from, to, thickness)."""
    x, y, z = at
    w, l, r = ENGINE_SIZES[size]
    half, fore = (1.8, -2.6) if design == "shaft" else (3.4, ENG_HALF)
    k = H.prof(z)
    y0 = max(y - ENG_OUT * r, -0.94 * H.RY * k)
    foot = (side * H.RX * k * math.sqrt(1.0 - (y0 / (H.RY * k)) ** 2), y0, z)
    return [((x, y, z - fore * l), (x, y, z + ENG_HALF * l), 2.0 * half * w), (foot, (x - side * 3.0 * w, y, z), 1.2 * r)]


def nacelle_stand_in(m, H, at, side):
    """stand_in_runs() drawn into m, for what the hull itself holds."""
    for p, q, t in stand_in_runs(H, at, side):
        beam(m, p, q, ST, t)


def nacelle_collision(at, size="large", design="barrel"):
    """A nacelle's own hull: its cowl, its propeller's spinner and its radiator, or a shaft-driven propeller's gearbox."""
    x, y, z = at
    m = Mesh()
    if design == "shaft":
        tube(m, x, y, z + 2.6, z + 4.6, 0.7, 2.2, 0, 10, cap0=0)
        tube(m, x, y, z + 4.6, z + ENG_HALF, 2.2, 1.5, 0, 10)
        tube(m, x, y, z + ENG_HALF, z + ENG_HALF + 1.8, 1.5, 0.3, 0, 10, cap1=0)
        return sized(m, at, ENGINE_SIZES[size])
    rings = ((-ENG_HALF - 1.6, 2.2), (-ENG_HALF, 4.0), (-2.0, 4.3), (5.0, 3.4), (ENG_HALF, 1.6), (ENG_HALF + 1.8, 0.3))
    for i, ((a, ra), (b, rb)) in enumerate(zip(rings, rings[1:])):
        tube(m, x, y, z + a, z + b, ra, rb, 0, 12, cap0=0 if i == 0 else None, cap1=0 if i == 4 else None)
    box(m, x - 1.6, x + 1.6, y - 6.4, y - 3.2, z - 8.0, z - 2.0, 0, bottom=True)
    return sized(m, at, ENGINE_SIZES[size])


# ---- the turrets: a seat, a cupola that traverses about the seat's axis, and guns or a rocket rack that elevate.
# Each is drawn about its seat's foot with its axis up and its barrels toward -Z (the cargo zeppelin's turret), then
# turned onto its mount: upside down under a car, about for one that looks aft.

TURRET_AT = 1.6                  # the traverse pivot over the seat's foot, the seat's top
GUN_AT = {False: 3.0, True: 5.0}  # the trunnions over the foot: a gun turret's, a flak turret's
MUZZLE = {False: 6.5, True: 3.6}  # the muzzle ahead of the trunnions


def turret_frame(ventral, aft):
    return rot(ry=180.0 if aft else 0.0) @ rot(rz=180.0 if ventral else 0.0)


DECK_SHOW = 0.3          # how far the deck a seat is set in lies under the traverse pivot
SEAT = (4.8, 3.35)       # a seat's plinth at its foot, and its collar
DECK_SEAT = (3.6, 3.35)  # a seat set in a deck: the collar with the deck round it, and next to no plinth
SEAT_DROP = 0.3          # how far a seat's foot reaches under the surface it stands on
SEAT_CLEAR = 0.25        # the least a plinth's ring stands over the surface, else it goes under it
COLLAR = (3.05, 1.85)    # the collar's bore, clear of a flak drum's 2.9 m, and its top over the seat's foot
PLINTH = ((0.0, 0.0), (0.38, 0.35), (0.82, 0.75), (1.0, 1.0))   # (share of the way in to the collar, of the way up to it)
FAIR = (2.5, 0.6, 1.7)   # a plinth reaches further where its collar stands over this, this much per metre more, to this share of r[0]


def turret_seat(m, at, ventral=False, aft=False, sink=0.0, foot=None, r=SEAT, k=PL):
    """The seat a turret stands in, into m: a plinth in k, the material of what it stands on, that fairs from the surface
    under it in to a steel ring collar round the turret's foot, so on the envelope it reads as the canvas swelling up to
    the turret. The surface is foot(x, z), or, without one, flat sink metres under the seat's foot. The plinth's foot
    reaches SEAT_DROP under the surface and each of its rings follows the surface under it, so a seat on a curve neither
    floats over it nor stands buried in it."""
    R, n = turret_frame(ventral, aft), 16
    bore, top = COLLAR
    surface = (lambda p: foot(*(V(at) + R @ p)[[0, 2]]) - at[1]) if foot else (lambda p: -sink)
    rings, buried, collar = [], [], []
    for i in range(n):
        d = V((math.cos(2 * math.pi * i / n), 0.0, math.sin(2 * math.pi * i / n)))
        # Where the surface falls steeply away, as down a bow, the plinth reaches further out, so it fairs in and does not
        # stand as a skirt; where the collar stands less than FAIR[0] over the surface at r[0] it reaches r[0].
        reach = r[0]
        for _ in range(6):
            reach = min(max(r[0], r[0] + FAIR[1] * (top - 0.25 - surface(d * reach) - FAIR[0])), FAIR[2] * r[0])
        ps = [d * (reach + (r[1] - 0.05 - reach) * u) for u, _ in PLINTH]
        ys = [surface(p) for p in ps] + [surface(d * r[1])]
        # The collar starts over the highest surface out to the plinth's foot, so a deck or a steep bow neither buries it
        # nor folds the plinth back under it.
        base = min(max(1.15, max(ys) + 0.1), top - 0.25)
        hs = [y + (base - y) * v for y, (_, v) in zip(ys, PLINTH)]
        # A ring point that would stand less than SEAT_CLEAR over the surface, as where the bow rises behind the seat or on a
        # deck, goes SEAT_DROP under it instead: a plinth lying on the skin z-fights it in streaks and bakes dark.
        sunk = [j == 0 or h < y + SEAT_CLEAR for j, (h, y) in enumerate(zip(hs, ys))]
        rings.append([p + V((0.0, y - SEAT_DROP if s else h, 0.0)) for p, y, h, s in zip(ps, ys, hs, sunk)])
        buried.append(sunk)
        collar.append([d * r[1] + V((0.0, base, 0.0)), d * r[1] + V((0.0, top, 0.0)), d * bore + V((0.0, top, 0.0)),
                       d * bore + V((0.0, TURRET_AT, 0.0))])
    b = Mesh()
    for i in range(n):
        j, out = (i + 1) % n, V((math.cos(2 * math.pi * (i + 0.5) / n), 0.0, math.sin(2 * math.pi * (i + 0.5) / n)))
        for a in range(len(PLINTH) - 1):
            if all(buried[c][e] for c in (i, j) for e in (a, a + 1)):
                continue
            # Wound to face up: where the plinth dips toward the collar its face looks inward, and an outward hint culls it.
            poly(b, [rings[i][a], rings[j][a], rings[j][a + 1], rings[i][a + 1]], k, UP + 0.25 * out)
        poly(b, [rings[i][-1], rings[j][-1], collar[j][0], collar[i][0]], ST, UP)
        poly(b, [collar[i][0], collar[j][0], collar[j][1], collar[i][1]], ST, out)
        poly(b, [collar[i][1], collar[j][1], collar[j][2], collar[i][2]], ST, UP)
        poly(b, [collar[i][2], collar[j][2], collar[j][3], collar[i][3]], ST, -out)
    poly(b, [c[3] for c in collar], ST, UP)
    put(m, b, R, at)


# A gun turret's ring: its radius on the traverse pivot, at its top, and its top over the foot, level with the collar's
# top so the guns depress to 17 degrees before they meet the collar.
RING = (2.7, 2.45, 1.85)
BALL = (2.6, 2.0)         # the glazed ball's middle over the foot and its radius
SLOT = 1.1                # the gun slot's half-width, clear of the guns' 1 m breech
SLOT_TOP = 105.0          # how far the slot runs up and over the ball from ahead, in degrees about its middle, past straight up
BALL_ROWS = (0.0, 0.55, 1.1, 1.35, 1.6, 1.85)   # the frame's planes across the trunnion axis, out from the barrels' plane
BALL_COLS = 12


def rib(m, p, q, c, k, w=0.12, h=0.06):
    """A raised frame strip from p to q on a surface curving about c: a top and two sloped sides."""
    p, q = V(p), V(q)
    n = (p + q) / 2 - c
    n /= np.linalg.norm(n)
    s = np.cross(q - p, n)
    s *= w / 2 / np.linalg.norm(s)
    top = [p + s * 0.6 + n * h, q + s * 0.6 + n * h, q - s * 0.6 + n * h, p - s * 0.6 + n * h]
    poly(m, top, k, n)
    poly(m, [p + s, q + s, top[1], top[0]], k, s + n * 0.2)
    poly(m, [p - s, q - s, top[2], top[3]], k, -s + n * 0.2)


def dome(m):
    """A gun turret's cupola about its foot, into m: a steel ring that turns in the collar and a ball on it, glazed in
    framed panes, with a dark slot up its front and over its crown that the guns elevate in. The ball is lofted about the
    trunnion axis (X), so the slot is the band between two of its planes and holds the barrels at every elevation. Its
    metal is bare steel, never the owner's painted plate, so a bright livery leaves the frame reading as metal over glass."""
    lo, (r0, r1, yb), (yc, R) = TURRET_AT, RING, BALL
    xs = [-R] + [-x for x in BALL_ROWS[:0:-1]] + list(BALL_ROWS) + [R]
    c = V((0.0, yc, 0.0))

    def row(x):
        """The row's points ahead (u 0) round over the crown to astern (u 1), clipped to the ring's top."""
        rho = math.sqrt(max(R * R - x * x, 0.0))
        lo_ = math.asin(max(-1.0, (yb - yc) / rho)) if rho > yc - yb else -math.pi / 2
        return [V((x, yc + rho * math.sin(f), -rho * math.cos(f))) for f in np.linspace(lo_, math.pi - lo_, BALL_COLS + 1)]
    rows = [row(x) for x in xs]
    edges = set()
    for a in range(len(xs) - 1):
        xm = (xs[a] + xs[a + 1]) / 2
        for i in range(BALL_COLS):
            q = [rows[a][i], rows[a][i + 1], rows[a + 1][i + 1], rows[a + 1][i]]
            mid = sum(q) / 4
            phi = math.degrees(math.atan2(mid[1] - yc, -mid[2])) % 360.0
            phi = phi - 360.0 if phi > 270.0 else phi
            if abs(xm) < SLOT and phi < SLOT_TOP:
                k = DK
            elif abs(xm) < BALL_ROWS[-1] and 5.0 < phi < 175.0:
                k = GL
                edges.update(tuple(sorted((tuple(p), tuple(r)))) for p, r in zip(q, q[1:] + q[:1]) if np.linalg.norm(p - r) > 1e-6)
            else:
                k = FS
            poly(m, q, k, mid - c)
    # The side caps close down to the ring's top, so no gap shows under the trunnion bosses.
    for a in (1, len(xs) - 2):
        poly(m, [rows[a][0], rows[a][-1], rows[a - 1 if a == 1 else a + 1][0]], FS, V((xs[a], yb - yc, 0.0)))
    for p, r in edges:
        rib(m, p, r, c, FS)
    # The ring, and its top in to the ball's foot, on the same bearings as the ball's foot.
    foot = [r[0] for r in rows[1:-1]] + [r[-1] for r in rows[-2:0:-1]]
    ang = [math.atan2(p[2], p[0]) for p in foot]
    for i in range(len(foot)):
        j = (i + 1) % len(foot)
        da, db = V((math.cos(ang[i]), 0.0, math.sin(ang[i]))), V((math.cos(ang[j]), 0.0, math.sin(ang[j])))
        poly(m, [foot[i], foot[j], db * r1 + UP * yb, da * r1 + UP * yb], FS, UP)
        poly(m, [da * r0 + UP * lo, db * r0 + UP * lo, db * r1 + UP * yb, da * r1 + UP * yb], FS, (da + db) / 2)


# A ball turret's armoured ball: its radius about the trunnions, its rows and columns, and the vision port's half-width
# and its band above the guns, in degrees up from straight ahead.
GUNNER_BALL = (1.85, 9, 12)
GUNNER_PORT = (0.75, 30.0, 70.0)
SOCKET = (2.0, 2.4)   # a ball's bearing out from the socket's foot, and the ball's middle out from its bearing
LIP = (-1.8, -1.6, 0.6, 0.75, 1.3, 1.15)   # the socket's lip off the ball's middle: its foot and its rim, inside and out


def socket_frame(axis, ahead=False):
    """What turns a turret drawn about its foot, axis up and barrels toward -Z, onto a socket whose free end points along
    axis: barrels at rest toward -Z on an upright socket or where ahead, else straight down."""
    d = V(axis) / np.linalg.norm(axis)
    z = V((0.0, 0.0, 1.0)) if ahead or abs(d[1]) > 0.9 else V((0.0, 1.0, 0.0))
    z = z - d * np.dot(z, d)
    z /= np.linalg.norm(z)
    return np.column_stack((np.cross(d, z), d, z))


def gunner_ball(yoke, ball, barrels, mz, pintle=True):
    """A ball turret in an open socket about its foot, its axis out of the socket: a flange and a pintle standing out of
    the mount, a bearing on it with a fork whose cheeks hold the ball's trunnions and an open ring round the ball's back
    (yoke, which traverses about the axis), and an armoured ball with a mantlet, a glazed port over it and the guns
    through it (ball, which elevates whole about the trunnions). Only a cone back into the mount is out of its reach.
    Without pintle the socket's base is its mount's own (socket_base)."""
    R, rows, cols = GUNNER_BALL
    b = SOCKET[0]
    g = b + SOCKET[1]
    if pintle:
        A.frustum(yoke, 0.0, 0.0, 1.9, 1.6, -0.3, 0.3, 14, ST, top=ST)
        A.frustum(yoke, 0.0, 0.0, 1.0, 0.85, 0.3, b, 12, FS)
    A.frustum(yoke, 0.0, 0.0, 1.35, 1.25, b, b + 0.3, 14, ST, top=ST)
    box(yoke, -(R + 0.5), R + 0.5, b + 0.15, b + 0.45, -0.55, 0.55, FS, top=True, bottom=True)
    # The socket's lip: a collar hugging the ball's back, flaring open toward the free end, clear of its guns at the cone.
    n, (y0, y1, a0, a1, b1, b0) = 20, LIP
    ring = lambda r, y: [V((r * math.cos(2 * math.pi * i / n), g + y, r * math.sin(2 * math.pi * i / n))) for i in range(n)]
    lip = (ring(a0, y0), ring(a1, y1), ring(b1, y1), ring(b0, y0))
    for (u, v), face in zip(zip(lip, lip[1:] + lip[:1]), (-1, "up", 1, "down")):
        for i in range(n):
            j = (i + 1) % n
            q = [u[i], u[j], v[j], v[i]]
            mid = sum(q) / 4
            poly(yoke, q, ST, UP if face == "up" else -UP if face == "down" else face * V((mid[0], 0.0, mid[2])))
    for s in (-1, 1):
        box(yoke, *sorted((s * (R + 0.15), s * (R + 0.5))), b + 0.15, g + 0.55, -0.7, 0.7, FS, top=True)
        box(yoke, *sorted((s * (R + 0.5), s * (R + 0.75))), g - 0.4, g + 0.4, -0.4, 0.4, ST, top=True, bottom=True)
    c = V((0.0, g, 0.0))
    xs = [R * math.sin(f) for f in np.linspace(-math.pi / 2, math.pi / 2, rows)]
    ring = lambda x: [c + V((x, math.sqrt(max(R * R - x * x, 0.0)) * math.sin(t), -math.sqrt(max(R * R - x * x, 0.0)) * math.cos(t)))
                      for t in np.linspace(0.0, 2 * math.pi, cols + 1)]
    pts = [ring(x) for x in xs]
    for a in range(rows - 1):
        xm = (xs[a] + xs[a + 1]) / 2
        for i in range(cols):
            q = [pts[a][i], pts[a][i + 1], pts[a + 1][i + 1], pts[a + 1][i]]
            up = 360.0 * (i + 0.5) / cols
            k = GL if abs(xm) < GUNNER_PORT[0] and GUNNER_PORT[1] < up < GUNNER_PORT[2] else FS
            poly(ball, q, k, sum(q) / 4 - c)
    # Two bolted bands round the ball either side of the port, standing proud of the plates.
    for a in (2, rows - 3):
        for i in range(cols):
            rib(ball, pts[a][i], pts[a][i + 1], c, ST, w=0.18, h=0.08)
    box(ball, -0.95, 0.95, g - 0.55, g + 0.45, -(R + 0.35), -(R - 0.6), ST, top=True, bottom=True)
    for x in ((-0.5, 0.5) if barrels == 2 else (0.0,)):
        tube(ball, x, g, -(R + 0.35), -4.6, 0.22, 0.2, FS, 8)
        tube(ball, x, g, -4.6, -mz, 0.13, 0.11, CA, 6, cap1=DK)


def turret_hull(flak, top):
    """A turret's hull about its foot, the same from every side since the turret turns in it: the collar, and the ball on it,
    or the drum and its rocket rack."""
    if flak:
        rings = ((0.0, SEAT[1]), (COLLAR[1], SEAT[1]), (COLLAR[1], 2.9), (TURRET_AT + 1.6, 2.6), (TURRET_AT + 1.6, 2.0), (top, 2.0))
    else:
        yc, R = BALL
        rings = ((0.0, SEAT[1]), (COLLAR[1], SEAT[1])) + tuple((yc + R * math.sin(f), max(0.3, R * math.cos(f))) for f in np.radians((0.0, 35.0, 65.0, 88.0)))
    m, n = Mesh(), 12
    ring = lambda y, r: [V((r * math.cos(2 * math.pi * i / n), y, r * math.sin(2 * math.pi * i / n))) for i in range(n)]
    for (ya, ra), (yb, rb) in zip(rings, rings[1:]):
        a, b = ring(ya, ra), ring(yb, rb)
        for i in range(n):
            j = (i + 1) % n
            poly(m, [a[i], a[j], b[j], b[i]], 0, ((a[i] + a[j])[0], ra - rb, (a[i] + a[j])[2]))
    poly(m, ring(*rings[0]), 0, (0, -1, 0))
    poly(m, ring(*rings[-1]), 0, (0, 1, 0))
    return m


def socket_hull():
    """A ball turret's hull about its socket's foot: the pintle, and the ball in its lip."""
    m, n, g, R = Mesh(), 12, sum(SOCKET), GUNNER_BALL[0]
    rings = ((0.0, 1.9), (SOCKET[0], 1.3), (g - 1.3, 2.9), (g + 0.6, 2.9), (g + R, 0.6))
    ring = lambda y, r: [V((r * math.cos(2 * math.pi * i / n), y, r * math.sin(2 * math.pi * i / n))) for i in range(n)]
    for (ya, ra), (yb, rb) in zip(rings, rings[1:]):
        a, b = ring(ya, ra), ring(yb, rb)
        for i in range(n):
            j = (i + 1) % n
            poly(m, [a[i], a[j], b[j], b[i]], 0, ((a[i] + a[j])[0], ra - rb, (a[i] + a[j])[2]))
    poly(m, ring(*rings[0]), 0, (0, -1, 0))
    poly(m, ring(*rings[-1]), 0, (0, 1, 0))
    return m


def turret_parts(at, flak, barrels, ventral, aft, rng, axis=None, pintle=True):
    """A turret on the seat at at: its cupola, its guns (a flak turret's rocket rack), the burnt cupola a dead one
    leaves, its hull, and its marks (traverse pivot, trunnions, muzzle) as points. With axis, a ball gun turret in a socket
    pointing along it: its cupola is its yoke and its guns its whole ball (gunner_ball)."""
    ball = axis is not None
    cupola, guns, R = Mesh(), Mesh(), socket_frame(axis) if ball else turret_frame(ventral, aft)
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
    elif ball:
        gunner_ball(cupola, guns, barrels, mz, pintle)
        g, top = sum(SOCKET), sum(SOCKET) + GUNNER_BALL[0]
    else:
        dome(cupola)
        for x in ((-0.6, 0.6) if barrels == 2 else (0.0,)):
            tube(guns, x, g, -1.5, -4.4, 0.22, 0.2, FS, 8)
            tube(guns, x, g, -4.4, -mz, 0.13, 0.11, CA, 6, cap1=DK)
        box(guns, -1.0, 1.0, g - 0.35, g + 0.35, -2.6, -1.2, FS, bottom=True)
        top = TURRET_AT + 2.8
    # A ball's wreck is the whole ball burnt, since its guns' node goes with the cupola's.
    wreck = A.charred(put(K.moved(cupola), guns) if ball and not flak else cupola, rng, 0.8)
    col = K.moved(socket_hull() if ball else turret_hull(flak, top), R, at)
    marks = [tuple(V(at) + R @ V(p)) for p in ((0.0, SOCKET[0] if ball else TURRET_AT, 0.0), (0.0, g, 0.0), (0.0, g, -mz))]
    return K.moved(cupola, R, at), K.moved(guns, R, at), K.moved(wreck, R, at), col, marks


# ---- the part kit: turrets and nacelles baked once into zeppelin_parts, each drawn about its own foot with its axis up
# and its barrels toward -Z, which a class's mounts place at load time. A part's id is its design and its size in
# hundredths, gun2_top_048; a nacelle's is nacelle_<design>_<size>_<plain or seated>.

PARTS = "zeppelin_parts"
DESIGNS = ("gun1_top", "gun2_top", "flak_top", "gun1_ball", "gun2_ball") + tuple(
    "%s_ball_%s" % (g, b) for g in ("gun1", "gun2") for b in ("bracket", "drum", "sponson"))
CLEAR = 0.3   # the least room a turret's guns keep from its own base and its mount, in the kit's metres


def part_id(design, size):
    return "%s_%03d" % (design, round(100 * size))


def design_of(t, base):
    """A turret line's design: its own part, else its kind, barrels and mount, an outrigger's, a boom's or a tail's ball on base and
    a side turret's on the drum, which stands in the envelope."""
    if "part" in t:
        return t["part"]
    if t["kind"] == "flak":
        return "flak_top"
    gun = "gun%d" % t.get("barrels", 1)
    if t.get("mount") != "ball":
        return gun + "_top"
    return gun + "_ball" + ("_" + base if t["place"] in ("outrigger", "boom", "tail") else "_drum" if t["place"] == "side" else "")


def socket_base(m, kind):
    """The fixed base an outrigger's ball socket stands in, about the socket's foot in the turret's frame: its axis up
    out of the platform's rim, the platform's deck toward +Z. bracket: a ring held past the end of a gangway
    (BRACKET_DECK) by girder arms off its edges and underside, the upper pair a handhold; drum: an armoured drum the platform runs out into; sponson: a round bay of the deck carrying a flush ring."""
    b = SOCKET[0]
    if kind == "bracket":
        hw, top, under, _ = BRACKET_DECK
        A.frustum(m, 0.0, 0.0, 1.55, 1.45, b - 0.45, b, 16, ST, top=ST)
        for s in (-1, 1):
            beam(m, (s * hw, -0.6, top), (s * 1.0, b - 0.25, 1.05), FG, 0.26)
            beam(m, (s * hw, -2.2, under), (s * 1.0, b - 0.25, -1.05), FG, 0.32)
            beam(m, (s * hw, -0.6, under), (s * 1.0, b - 0.25, -1.05), CA, 0.14)
            beam(m, (s * hw, -2.2, under), (s * hw, -0.6, under), FG, 0.22)
            beam(m, (s * 1.0, b - 0.25, 1.05), (s * 1.0, b - 0.25, -1.05), FG, 0.22)
        beam(m, (0.0, -2.2, under), (0.0, b - 0.4, -0.9), FS, 0.5)
    elif kind == "drum":
        A.frustum(m, 0.0, 0.0, 1.75, 1.75, -1.6, b - 0.2, 16, FP)
        A.frustum(m, 0.0, 0.0, 1.95, 1.85, b - 0.2, b, 16, ST, top=ST)
        for y in (-0.6, 0.6):
            A.frustum(m, 0.0, 0.0, 1.82, 1.82, y - 0.1, y + 0.1, 16, ST)
    else:
        tube(m, 0.0, 0.0, -0.67, 0.67, 1.85, 1.85, PL, 16, cap0=FS, cap1=DE)
        A.frustum(m, 0.0, 0.0, 1.5, 1.4, 1.75, b, 16, ST, top=ST)
    return m


def keep_out(design):
    """What a design's guns may not reach, about its foot, axis up: the mount under a height, and cylinders about the
    axis as (y0, y1, inner radius, outer radius), each in the turret's frame; boxes (x0, x1, y0, y1, z0, z1) are fixed
    to the mount, so they are tested at every traverse."""
    cyls, boxes = [], []
    if "_ball" in design:
        b, g = SOCKET[0], sum(SOCKET)
        cyls += [(b, b + 0.3, 0.0, 1.35), (g + LIP[0], g + LIP[1], LIP[2], LIP[4])]
        base = design.split("_ball")[1].strip("_")
        if base == "":
            cyls += [(-0.3, 0.3, 0.0, 1.9), (0.3, b, 0.0, 1.0)]
        elif base == "bracket":
            cyls += [(-2.2, b, 0.0, 2.0)]
        elif base == "drum":
            cyls += [(-1.6, b, 0.0, 1.95)]
        else:
            cyls += [(1.75, b, 0.0, 1.5)]
            boxes += [(-1.85, 1.85, -1.85, 1.85, -0.67, 0.67)]
        return 0.0, cyls, boxes
    # A top turret's seat stands in a deck as high as DECK_SHOW under its pivot, on an engine; elsewhere lower.
    return TURRET_AT - DECK_SHOW, cyls + [(0.0, COLLAR[1], 0.0, SEAT[1])], boxes


def gun_points(design):
    """Points on a design's guns and mantlet about its trunnions, barrels toward -Z, with the radius they stand out."""
    flak = design.startswith("flak")
    mz = MUZZLE[flak]
    if flak:
        rack = [(x, y, z) for x in (-0.85, 0.0, 0.85) for y in (-0.42, 0.42) for z in np.linspace(1.6, -mz, 22)]
        return [(V(p), 0.34) for p in rack] + [(V((x, y, z)), 0.0) for x in (-1.55, 1.55) for y in (-0.95, 0.95) for z in (-2.3, 0.7)]
    two = design.startswith("gun2")
    if "_ball" in design:
        R0 = GUNNER_BALL[0]
        xs, start = ((-0.5, 0.5) if two else (0.0,)), R0 + 0.35
        mantlet = [(V((x, y, -(R0 + 0.35))), 0.0) for x in (-0.95, 0.95) for y in (-0.55, 0.45)]
    else:
        xs, start = ((-0.6, 0.6) if two else (0.0,)), 1.5
        mantlet = [(V((x, y, z)), 0.0) for x in (-1.0, 1.0) for y in (-0.35, 0.35) for z in (-2.6, -1.2)]
    return [(V((x, 0.0, z)), 0.22) for x in xs for z in np.linspace(-start, -mz, 24)] + mantlet


def _hits(design, pitch, yaw):
    """Whether a design's guns at pitch and traverse yaw (degrees) come within CLEAR of what keep_out bars."""
    g = sum(SOCKET) if "_ball" in design else GUN_AT[design.startswith("flak")]
    floor, cyls, boxes = keep_out(design)
    p, y = math.radians(pitch), math.radians(yaw)
    Rx = np.array(((1, 0, 0), (0, math.cos(p), -math.sin(p)), (0, math.sin(p), math.cos(p))))
    Ry = np.array(((math.cos(y), 0, math.sin(y)), (0, 1, 0), (-math.sin(y), 0, math.cos(y))))
    for q, r in gun_points(design):
        a = Ry @ (Rx @ q) + V((0.0, g, 0.0))
        m = r + CLEAR
        if a[1] < floor + m:
            return True
        rad = math.hypot(a[0], a[2])
        if any(y0 - m < a[1] < y1 + m and ri - m < rad < ro + m and not (ri > 0 and rad < ri - m) for y0, y1, ri, ro in cyls):
            return True
        if any(x0 - m < a[0] < x1 + m and y0 - m < a[1] < y1 + m and z0 - m < a[2] < z1 + m for x0, x1, y0, y1, z0, z1 in boxes):
            return True
    return False


def clear_pitch(design):
    """The lowest elevation, in degrees under the plane square to the turret's axis, to which a design's guns swing at
    every traverse and keep CLEAR from their base and their mount: the edge of the arc the rigger gives it."""
    yaws = range(0, 360, 15)
    pitch = 0.0
    while pitch > -90.0 and not any(_hits(design, pitch - 0.5, y) for y in yaws):
        pitch -= 0.5
    return pitch


def _segment_hits(a, b, tris):
    """Whether segment ab crosses any of the triangles (n, 3, 3)."""
    if len(tris) == 0:
        return False
    d = b - a
    e1, e2 = tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0]
    h = np.cross(d, e2)
    det = np.einsum("ij,ij->i", e1, h)
    ok = np.abs(det) > 1e-9
    f = np.where(ok, 1.0 / np.where(ok, det, 1.0), 0.0)
    s = a - tris[:, 0]
    u = f * np.einsum("ij,ij->i", s, h)
    q = np.cross(s, e1)
    v = f * (q @ d)
    t = f * np.einsum("ij,ij->i", e2, q)
    return bool(np.any(ok & (u >= 0) & (v >= 0) & (u + v <= 1) & (t >= 0) & (t <= 1)))


def check_clear(design, pitch):
    """Sweeps a design's guns over its arc from pitch up, at every traverse, against its own drawn base (the seat's
    collar and plinth on a flat mount, or the socket's pintle, bearing, lip and base) and the mount's plane under its
    foot. Raises where a barrel crosses them."""
    flak, ball = design.startswith("flak"), "_ball" in design
    # The yoke traverses with the guns, so it is met in their frame; the seat or the socket's base stays on the mount.
    base, yoke = Mesh(), Mesh()
    if ball:
        kind = design.split("_ball")[1].strip("_")
        gunner_ball(yoke, Mesh(), 1, MUZZLE[False], kind == "")
        if kind:
            socket_base(base, kind)
        if kind == "bracket":
            hw, top, under, end = BRACKET_DECK
            for zz in (top, under):
                poly(base, [(-hw, -4.0, zz), (hw, -4.0, zz), (hw, end, zz), (-hw, end, zz)], FS)
    else:
        turret_seat(base, V((0.0, 0.0, 0.0)), r=SEAT)
    tris, turning = ([[V(pts[0]), V(pts[k]), V(pts[k + 1])] for pts, _, _ in m.faces for k in range(1, len(pts) - 1)] for m in (base, yoke))
    tris, turning = np.array(tris).reshape(-1, 3, 3), np.array(turning).reshape(-1, 3, 3)
    g = sum(SOCKET) if ball else GUN_AT[flak]
    mz, two = MUZZLE[flak], design.startswith("gun2")
    xs = (-0.85, 0.0, 0.85) if flak else ((-0.5, 0.5) if two and ball else (-0.6, 0.6) if two else (0.0,))
    start = -(GUNNER_BALL[0] + 0.35) if ball else (-2.6 if flak else -1.5)
    for pitch_at in np.linspace(pitch, 60.0, 13):
        for yaw in range(0, 360, 10):
            p, y = math.radians(pitch_at), math.radians(yaw)
            Rx = np.array(((1, 0, 0), (0, math.cos(p), -math.sin(p)), (0, math.sin(p), math.cos(p))))
            Ry = np.array(((math.cos(y), 0, math.sin(y)), (0, 1, 0), (-math.sin(y), 0, math.cos(y))))
            for x in xs:
                a, b = (Ry @ (Rx @ V((x, 0.0, z))) + V((0.0, g, 0.0)) for z in (start, -mz))
                c, d = (Rx @ V((x, 0.0, z)) + V((0.0, g, 0.0)) for z in (start, -mz))
                if min(a[1], b[1]) < (0.0 if ball else TURRET_AT - DECK_SHOW) or _segment_hits(a, b, tris) or _segment_hits(c, d, turning):
                    raise SystemExit("PARTS: %s's guns at %.1f deg, traverse %d, cross its base" % (design, pitch_at, yaw))


def part_pieces(pid):
    """A part's meshes by piece and its marks by name, about its foot, at its size: a turret's cupola, guns, wreck,
    col, its socket's base and its marks at, gun_at and firepoint; a nacelle's shell, prop, wreck, col and its hub; a
    strut's or a condenser's body and its burnt wreck."""
    rng = seeded(PARTS, pid)
    if pid in STRUTS or pid == "condenser":
        body = Mesh()
        if pid == "condenser":
            condenser(body)
        else:
            box(body, 0.0, STRUT[0], -STRUT[1] / 2, STRUT[1] / 2, -STRUT[1] / 2, STRUT[1] / 2, STRUTS[pid], bottom=True)
        return {"body": body, "wreck": scorched(body, rng)}, {}
    if pid.startswith("nacelle_"):
        _, design, size, kind = pid.split("_")
        at, seat = V((0.0, 0.0, 0.0)), kind == "seated"
        return ({"shell": nacelle_shell(at, seat, size, design), "prop": propeller(at, size, design), "wreck": shell_wreck(at, rng, seat, size, design),
                 "col": nacelle_collision(at, size, design)},
                {"hub": hub(at, size)})
    design, size = pid.rsplit("_", 1)
    f = int(size) / 100.0
    ball = "_ball" in design
    kind = design.split("_ball")[1].strip("_") if ball else ""
    cupola, guns, wreck, col, marks = turret_parts(V((0.0, 0.0, 0.0)), design.startswith("flak"), 2 if design.startswith("gun2") else 1,
                                                   False, False, rng, (0.0, 1.0, 0.0) if ball else None, kind == "")
    pieces = {"cupola": cupola, "guns": guns, "wreck": wreck, "col": col}
    if kind:
        pieces["base"] = socket_base(Mesh(), kind)
    S = np.eye(3) * f
    return ({k: K.moved(m, S) for k, m in pieces.items()},
            {k: tuple(S @ V(p)) for k, p in zip(("at", "gun_at", "firepoint"), marks)})


def piece_names(node, pid):
    """Where each piece and mark of part pid lands in a hull, at the mount node names: turret<i> (or flak_turret<i>) for a
    turret, <l or r>eng<i> for a nacelle and for what holds it, whose bodies join the nacelle's and whose burnt ones stay up.
    A strut at mid is the stand-in's alone and one at near0 fixed structure, as an outrigger turret's gangway is, whose hull
    takes node."""
    if pid.startswith("walk_"):
        return {"body": "near0", "col": node}
    if pid in STRUTS or pid == "condenser":
        return {"body": node} if node in ("mid", "near0") else {"body": node, "wreck": node + "_wreck"}
    if pid.startswith("nacelle_"):
        loose = {"loose%d" % i: "%s_loose%d" % (node, i) for i in range(loose_count(pid.split("_")[1]))}
        return {"shell": node, "prop": node + "_prop", "wreck": node + "_pod_wreck", "col": "col_" + node, "hub": node + "_hub", **loose}
    prefix, i = node.split("turret")
    names = {"cupola": node, "guns": "%sgun%s" % (prefix, i), "wreck": node + "_wreck", "col": "col_" + node,
             "at": node + "_at", "gun_at": "%sgun%s_at" % (prefix, i), "firepoint": "%sfirepoint%s" % (prefix, i)}
    if "_ball_" in pid.rsplit("_", 1)[0]:
        names["base"] = node + "_base"
    return names


# ---- the hooks: a trapeze, a side crane and a stern crane. Each is drawn deployed, as a fixed base and an arm that
# carries the hook. crane_<kind>() returns (mesh, arm, pivot, col, hoist): arm the indices of the mesh's faces that move,
# pivot the arm's hinge, col the arm's own hull, hoist the faces that reel in first (none but a side crane's). The bake
# takes the mesh whole; swing() then parts the arm and the hoist off it.
# Each kind's motion, deployed (as drawn) to stowed: the path, the seconds it takes and its end. TUNE.

SWINGS = {"side": ("rotation", 4.0, (0.0, -90.0, 0.0)), "trapeze": ("rotation", 3.0, (-90.0, 0.0, 0.0)), "lift": ("location", 3.0, (0.0, 14.3, 0.0)),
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


# A side crane's jib stands in a car's wall behind a door, measured from the car: its mast this far inboard of the wall, the
# jib's top this far under the roof, the jib's depth at its root and its tip, a man's height over the gangway, and its
# half-width at each. The hoist reels in over
# SIDE_REEL's seconds to its share of the drop before the jib swings in, so nothing hangs below the car when it is stowed.
SIDE_INSET = 2.5
SIDE_HEAD = 1.2
SIDE_JIB = (4.6, 2.5, 1.6, 0.7)
SIDE_REEL = (1.0, 0.02)


SIDE_SPAN = 13.0   # the Balmoral's half-span, the widest airframe a player flies, its flares left out (zeppelin-classes.md, Evidence)
SIDE_CLEAR = 2.0   # how far a hung plane's wingtip keeps off the car's wall and every part out on its flank


def side_out(gx, parts, y, z):
    """A side hook's distance out from the middle, for a plane hung at height y and station z: its inboard wingtip keeps
    SIDE_CLEAR off the car's wall at gx and off each part (x out, height, z, reach) within SIDE_SPAN of its height from
    SIDE_SPAN ahead of the hook aft, where the plane flies in."""
    near = [x + r for x, py, pz, r in parts if abs(py - y) < SIDE_SPAN + r and pz + r > z - SIDE_SPAN]
    return max([gx] + near) + SIDE_SPAN + SIDE_CLEAR


def side_doorway(hook, gx, gy1):
    """The door a side crane hooking at hook swings through, in a car's wall gx out from the middle under a roof at gy1:
    (z0, z1, bottom, top), from ahead of the mast's sweep to past the stowed jib's tip."""
    top = gy1 - SIDE_HEAD
    reach = hook[0] + 1.2 - (gx - SIDE_INSET)
    return hook[2] - SIDE_JIB[2] - 1.0, hook[2] + reach + 1.0, top - SIDE_JIB[0] - 0.4, top + 0.4


def side_back(gx):
    """How far out from the middle a side crane's well reaches in from the wall, behind the stowed jib."""
    return gx - SIDE_INSET - SIDE_JIB[2] - 0.6


def stow_seconds(kind, hoist):
    """When a crane's arm is stowed, after its hoist has reeled in."""
    return SWINGS[kind][1] + (SIDE_REEL[0] if hoist else 0.0)


def beam_hull(a, b):
    """The closed hull of a tapering girder between its end sections a and b, each the same points in the same order round."""
    m, a, b = Mesh(), [V(p) for p in a], [V(p) for p in b]
    ca, cb = sum(a) / len(a), sum(b) / len(b)
    for i in range(len(a)):
        j = (i + 1) % len(a)
        q = [a[i], a[j], b[j], b[i]]
        poly(m, q, 0, sum(q) / 4 - (ca + cb) / 2)
    poly(m, a, 0, ca - cb)
    poly(m, b, 0, cb - ca)
    return m


def crane_side(hook, gx, gy1, flank=1):
    """A lattice jib on a mast inside a car's wall, gx out from the middle under a roof at gy1, swung out through the wall's
    door with its hoist hanging from its tip to the hook at hook. Drawn to starboard; flank -1 turns it about the station to
    port. To stow, the hoist reels up to the tip and the jib swings aft about the mast into the car. The pilot climbs a
    rope ladder beside the hoist's cable, walks the gangway in the jib and leaves by a door in the well's back wall.
    Returns (mesh, arm, pivot, col, hoist), hoist the faces that reel."""
    m = Mesh()
    x, y, z = hook
    mx, top = gx - SIDE_INSET, gy1 - SIDE_HEAD
    root, tipd, rw, tw = SIDE_JIB
    tip = x + 1.2
    _, _, yb, yt = side_doorway(hook, gx, gy1)
    square = lambda yy: [(mx - 1.0, yy, z - 1.0), (mx + 1.0, yy, z - 1.0), (mx + 1.0, yy, z + 1.0), (mx - 1.0, yy, z + 1.0)]
    # The mast from the well's floor to its ceiling, and the slewing ring under the jib's root.
    lattice(m, square(yb), square(yt), FG, 4, t=0.3)
    A.frustum(m, mx, z, 1.9, 1.9, top - root - 0.3, top - root, 14, FS, top=FS)
    back = (side_back(gx), yb + 0.05, z + 3.6)
    K.obox(m, back, (1, 0, 0), -0.85, 0.85, 0, 2.35, 0.0, 0.12, FS)
    K.face_on(m, back, (1, 0, 0), -0.65, 0.65, 0.1, 2.15, PL, lift=0.14)
    first = len(m.faces)
    y0, y1 = top - root, top - 0.3 - tipd
    lattice(m, [(mx - 1.0, top, z - rw), (mx - 1.0, top, z + rw), (mx - 1.0, y0, z + rw), (mx - 1.0, y0, z - rw)],
            [(tip, top - 0.3, z - tw), (tip, top - 0.3, z + tw), (tip, y1, z + tw), (tip, y1, z - tw)], FG, 16, t=0.45)
    under = lambda xx: y0 + (y1 - y0) * (xx - mx + 1.0) / (tip - mx + 1.0) + 0.3
    walk = [(mx + 1.0, under(mx + 1.0), z - 0.5), (mx + 1.0, under(mx + 1.0), z + 0.5), (tip - 2.0, under(tip - 2.0), z + 0.5), (tip - 2.0, under(tip - 2.0), z - 0.5)]
    poly(m, walk, FS, (0, 1, 0))
    poly(m, walk, FS, (0, -1, 0))
    rail(m, walk[0], walk[3], FS, step=4.0)
    rail(m, walk[1], walk[2], FS, step=4.0)
    K.spoked(m, (x, (top - 0.3 + y1) / 2, z), 0.5, FS, n=12, spokes=4, t=0.14)
    arm = range(first, len(m.faces))
    first = len(m.faces)
    # The hoist: the cable from the tip's sheave and the hoop whose bar is the hook.
    apex = y + 2.4
    beam(m, (x, y1, z), (x, apex + 1.0, z), CA, 0.2)
    box(m, x - 0.5, x + 0.5, apex, apex + 1.0, z - 0.4, z + 0.4, FS, bottom=True)
    for a, b in (((0.0, apex), (1.6, y)), ((1.6, y), (-1.6, y)), ((-1.6, y), (0.0, apex))):
        beam(m, (x + a[0], a[1], z), (x + b[0], b[1], z), FS, 0.24)
    ladder(m, (tip - 2.2, y + 1.6, z), (tip - 2.2, under(tip - 2.0), z), CA, (1, 0, 0), w=0.7)
    for yy in np.arange(y + 3.0, y1, 4.0):
        beam(m, (tip - 2.2, yy, z), (x, yy, z), CA, 0.08)
    hoist = range(first, len(m.faces))
    col = beam_hull([(mx - 1.0, top, z - rw), (mx - 1.0, top, z + rw), (mx - 1.0, y0, z + rw), (mx - 1.0, y0, z - rw)],
                    [(tip + 0.3, top - 0.3, z - tw), (tip + 0.3, top - 0.3, z + tw), (tip + 0.3, y1, z + tw), (tip + 0.3, y1, z - tw)])
    pivot = (mx, y1, z)
    if flank < 0:
        turn = rot(ry=180.0)
        m, col = K.moved(m, turn, pivot=(0.0, 0.0, z)), K.moved(col, turn, pivot=(0.0, 0.0, z))
        pivot = (-mx, y1, z)
    return m, arm, pivot, col, hoist


# The trapeze after the Pandora's hookup crane, measured off the original: its drop from hinge to hook point, its telescoped
# lattice stages each as (from, to as shares of the drop, width across, depth along the hull), its hoop's width,
# and its base plate's length behind the hinge. A boom of another drop keeps the stages' shares and widens with a longer one.
TRAPEZE_BOOM = (15.8, ((0.0, 0.36, 1.0, 1.4), (0.354, 0.64, 0.8, 1.1), (0.633, 0.943, 0.4, 0.7)), 1.4, 6.1)
# An open trapeze's hinge this far under the skin it hangs from. Behind a hull door: its hinge this high over the floor, the
# door this far ahead of and aft of the hook, and the well's ceiling this far over the hinge, so the folded boom lies inside
# and the door shuts under it.
TRAPEZE_HANG = 3.5
TRAPEZE_RISE = 11.0
TRAPEZE_DOOR = (4.0, 26.0)
TRAPEZE_HEAD = 7.0


def trapeze_hatch(m, z, face, half=0.75, ahead=1.5):
    """An open hatch in a skin or ceiling at y face(z), over a ladder at z: its dark opening in a plate frame, and its
    leaf hung down from the forward edge."""
    za, zb = z - ahead, z + 0.5
    flat = lambda x0, x1, z0, z1, lift, k: poly(m, [(x0, face(z0) - lift, z0), (x1, face(z0) - lift, z0), (x1, face(z1) - lift, z1), (x0, face(z1) - lift, z1)], k, (0, -1, 0))
    flat(-half, half, za, zb, 0.06, DK)
    for x0, x1, z0, z1 in ((-half - 0.2, -half, za - 0.2, zb + 0.2), (half, half + 0.2, za - 0.2, zb + 0.2), (-half, half, za - 0.2, za), (-half, half, zb, zb + 0.2)):
        yb = min(face(z0), face(z1))
        box(m, x0, x1, yb - 0.16, yb + 0.3, z0, z1, FS, bottom=True)
    yh = face(za)
    box(m, -half, half, yh - ahead - 0.4, yh - 0.1, za - 0.1, za, PL, bottom=True)


def trapeze_mount(m, py, top, lz, s, plate, w0, z, well):
    """An open trapeze's fixed part: the base plate clear over the folded boom, its cheeks down to the hinge pin, the scissors
    up to top, and over the boom's ladder at lz a ladder on to the hatch."""
    bx, by, bz = plate
    box(m, -bx, bx, by, by + 0.3, z - 1.0, bz, FS, bottom=True)
    for sx in (-1, 1):
        box(m, min(sx * (w0 / 2 + 0.1), sx * (w0 / 2 + 0.4)), max(sx * (w0 / 2 + 0.1), sx * (w0 / 2 + 0.4)), py - 0.6, by, z - 0.8, z + 0.8, FS, bottom=True)
        ya, yb = top(sx * bx, z - 1.0), top(sx * bx, bz)
        beam(m, (sx * bx, by + 0.3, z - 1.0), (sx * bx, yb, bz), FS, 0.3 * s)
        beam(m, (sx * bx, by + 0.3, bz), (sx * bx, ya, z - 1.0), FS, 0.3 * s)
        beam(m, (sx * bx, ya, z - 1.0), (sx * bx, yb, bz), FS, 0.3 * s)
    beam(m, (-bx, py, z), (bx, py, z), FS, 0.35 * s)
    face = lambda zz: top(0.0, zz) - (0.45 if well is None else 0.05)
    trapeze_hatch(m, lz, face)
    ladder(m, (0.0, py - 0.2, lz), (0.0, face(lz), lz), FS, (0, 0, -1), w=0.7)


def crane_trapeze(hook, py, top=None, well=None, bay=None):
    """A girder trapeze: a telescoped lattice boom hinged at py over its hook, hung on a base plate that a scissor frame each
    side holds up to top(x, z), the skin or the ceiling it hangs from. well, a hull door's dark well, joins the base. The boom
    folds aft about its hinge to stow. The pilot climbs a ladder up the boom's forward face, and one over it to a hatch that
    stands open in the skin or the ceiling. In a hangar bay, its opening bay metres either side of the middle, the boom runs
    between two guide beams instead, rises through them into the hull to stow, and its ladder leads into the hangar."""
    m = Mesh() if well is None else K.moved(well)
    x, y, z = hook
    drop, stages, hw, base = TRAPEZE_BOOM
    span = py - y
    s = max(1.0, span / drop)
    w0, d0 = stages[0][2] * s, stages[0][3] * s
    bx, by, bz = w0 / 2 + 0.7, py + d0 / 2 + 0.3, z + base * s
    lz = z - max(d0 / 2 + 0.5, 1.4)
    if bay:
        for zz in (lz - 0.7, z + d0 / 2 + 0.5):
            box(m, -bay, bay, py, py + 0.6, zz - 0.25, zz + 0.25, FS, bottom=True)
    else:
        trapeze_mount(m, py, top, lz, s, (bx, by, bz), w0, z, well)
    first = len(m.faces)
    # From over the pilot's head up to the fixed ladder's foot, held off each stage, all narrower than the first.
    ladder(m, (0.0, y + 1.6, lz), (0.0, py - 0.3, lz), FS, (0, 0, -1), w=0.7)
    for a, b, w, d in stages:
        for sx in (-0.35, 0.35):
            for u in (a + 0.04, min(b - 0.04, 1.0 - 1.8 / span)):
                beam(m, (sx, py - u * span, lz), (sx * min(1.0, w * s), py - u * span, z - d * s / 2), FS, 0.1)
    for a, b, w, d in stages:
        w, d, ya, yb = w * s, d * s, py - a * span, py - b * span
        corners = lambda yy: [(-w / 2, yy, z - d / 2), (w / 2, yy, z - d / 2), (w / 2, yy, z + d / 2), (-w / 2, yy, z + d / 2)]
        lattice(m, corners(ya), corners(yb), FG, max(2, int(round((ya - yb) / (1.2 * w)))), t=0.2 * w, lace=0.1 * w)
        box(m, -w / 2 - 0.08, w / 2 + 0.08, ya - 0.35, ya, z - d / 2 - 0.08, z + d / 2 + 0.08, FS, bottom=True)
    apex = py - stages[-1][1] * span
    for p, q in (((0.0, apex), (hw * s / 2, y)), ((hw * s / 2, y), (-hw * s / 2, y)), ((-hw * s / 2, y), (0.0, apex))):
        beam(m, (x + p[0], p[1], z), (x + q[0], q[1], z), FS, 0.2 * s)
    # The hull covers only the boom's upper stage, well clear of the plane hung on the hook, so a released plane drops free.
    col = K.col_box(-w0 / 2 - 0.3, w0 / 2 + 0.3, max(y + 4.1, py - 0.4 * span), py, z - d0 / 2 - 0.3, z + d0 / 2 + 0.3)
    return m, range(first, len(m.faces)), (0.0, py, z), col, ()


STERN_WALK = (7.0, 2.9)     # the gangway's height at its root, 81 m forward of the hook, and at the platform, 2 m forward


def stern_door(z, skin):
    """Where a stern crane hooked at z has its doorway on a cone of radius skin(z): (the door's z, its housing's forward end,
    the gangway's height there)."""
    walk = lambda zz: STERN_WALK[0] + (STERN_WALK[1] - STERN_WALK[0]) * (zz - z + 81.0) / 79.0
    door = next((zz for zz in np.arange(z - 75.0, z - 9.0, 0.5) if skin(zz) < walk(zz)), z - 75.0) + 2.5
    back = next((zz for zz in np.arange(door, z - 81.0, -0.5) if skin(zz) > walk(door) + 2.5), z - 81.0)
    return door, back, walk(door)


def stern_door_fin(kind, door, walk, sz=1.0, sr=1.0):
    """How far a tail's spine fin reaches aft of a stern crane's doorway at the doorway's height; under -2 m it stands clear."""
    reach = [-1e9]
    for _, d, _, st, *_ in fin_specs(kind, sz, sr):
        if d[1] > 0.99 and kind in TAILS:
            reach += [float(np.interp(y, [s[0] for s in st], [s[2] for s in st])) - door for y in np.arange(0.0, walk + 2.6, 0.5)]
    return max(reach)


def crane_stern(hook, skin):
    """A three-chord lattice boom out of the tail cone, 75 m forward of its hook, with a planked gangway along its
    top chord, a platform at its end and a ladder down beside the cable. The boom draws forward into the hull to
    stow. The doorway the gangway leaves by stays, a plated housing where the gangway meets the cone, skin(z) its radius."""
    m = Mesh()
    x, y, z = hook
    z0, z1 = z - 75.0, z + 1.0
    lattice(m, [(0, 6.0, z0), (5.0, -4.0, z0), (-5.0, -4.0, z0)], [(0, 2.4, z1), (0.9, 0.6, z1), (-0.9, 0.6, z1)], FG, 12, t=0.6, lace=0.3)
    gy0, gy1 = STERN_WALK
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
    door, back, walk = stern_door(z, skin)
    box(m, -1.5, 1.5, walk - 1.6, walk + 2.5, back, door, PL, bottom=True)
    K.obox(m, (0, walk - 0.1, door), (0, 0, 1), -1.3, 1.3, 0, 2.4, 0.0, 0.15, FS)
    K.face_on(m, (0, walk - 0.1, door), (0, 0, 1), -1.05, 1.05, 0.0, 2.15, DK, lift=0.17)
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
    # The boom with its gangway up to the rails, and the platform at its end.
    col = beam_hull([(-1.1, gy0 + 1.0, z0), (1.1, gy0 + 1.0, z0), (5.0, -4.0, z0), (-5.0, -4.0, z0)], [(-1.1, gy1 + 1.0, z1 - 3.0), (1.1, gy1 + 1.0, z1 - 3.0), (1.1, 0.6, z1 - 3.0), (-1.1, 0.6, z1 - 3.0)])
    K.put(col, K.col_box(-2.6, 2.6, 0.6, gy1 + 1.0, z1 - 3.0, z1 + 3.0))
    return m, list(range(hatch)) + list(range(first, len(m.faces))), (0.0, 0.0, z0), col, ()


def swing(obj, name, kind, arm, pivot, flank=1, hoist=()):
    """Parts the arm (face indices, as crane_<kind> gave them) off the baked obj[name] into obj[name + "_arm"],
    hinges it and its hull col_<name>_arm on pivot, and keys the action name: from deployed, as drawn, to stowed.
    The hook point hangs under the arm (the rigger's ParentOf), so it follows. A hoist's faces go to obj[name + "_hoist"]
    on the same hinge, which reels up over SIDE_REEL before the arm swings and then swings with it."""
    import bmesh
    base = obj[name]
    every = set(range(len(base.data.polygons)))
    parts = [(name + "_arm", set(arm))] + ([(name + "_hoist", set(hoist))] if hoist else [])
    moving = []
    for part, _ in parts:
        o = base.copy()
        o.data = base.data.copy()
        o.name = o.data.name = part
        bpy.context.scene.collection.objects.link(o)
        moving.append(o)
    for o, drop in [(base, set().union(*(f for _, f in parts)))] + [(o, every - f) for o, (_, f) in zip(moving, parts)]:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.faces[i] for i in sorted(drop)], context="FACES")
        bm.to_mesh(o.data)
        bm.free()
    for o in moving:
        obj[o.name] = o
        hinge(o, pivot)
    hinge(obj["col_" + name + "_arm"], pivot)
    path, seconds, end = SWINGS[kind]
    end = tuple(a * flank for a in end) if kind == "side" else end
    if not hoist:
        action(moving[0], name, path, [(0.0, (0.0, 0.0, 0.0)), (seconds, end)])
        return
    reel, share = SIDE_REEL
    turn = [(0.0, (0.0, 0.0, 0.0)), (reel, (0.0, 0.0, 0.0)), (reel + seconds, end)]
    action(moving[0], name, path, turn)
    scale = [(1.0, 1.0, 1.0), (1.0, share, 1.0), (1.0, share, 1.0)]
    action(moving[1], name, (path, "scale"), [(t, (v, s)) for (t, v), s in zip(turn, scale)])


def stow(obj, name, kind, flank=1, stowed=True):
    """Poses obj[name + "_arm"] and a hoist stowed, or back as drawn, for a review cell."""
    import mathutils
    path, _, (x, y, z) = SWINGS[kind]
    if kind == "side":
        y *= flank
    for o in [obj[n] for n in (name + "_arm", name + "_hoist") if n in obj]:
        o.rotation_euler = [math.radians(a) for a in (x, -z, y)] if path == "rotation" and stowed else (0.0, 0.0, 0.0)
        if path == "location":
            o.location = o.location + mathutils.Vector((x, -z, y)) * (1 if stowed else -1)
        if o.name.endswith("_hoist"):
            o.scale = (1.0, 1.0, SIDE_REEL[1] if stowed else 1.0)


# ---- cargo bay doors: two leaves under a floor, hinged at their outer edges, shut as drawn

DOORS = "bay_doors"
BAY_DOOR = (8.0, 6.0)   # a bay door's half-length, and the most its well rises over the floor, as a hangar bay's in a car


def bay_doors(near, gx, fy, z, depth, half=BAY_DOOR[0]):
    """A bay in a floor at fy, gx either side of the middle and half along it: its well, dark on all four sides and its
    back, depth deep over the opening, goes into near, and the two leaves that shut it come back as (left mesh, left
    hinge, right mesh, right hinge). The floor over the opening is the caller's to leave open."""
    ring = lambda zz: [V((gx - 0.1, fy, zz)), V((0.0, fy, zz)), V((-gx + 0.1, fy, zz))]
    K.put(near, door_well(ring, z - half, z + half, 0, 2, fy + depth))
    out = []
    for s in (-1, 1):
        leaf = Mesh()
        x0, x1 = sorted((0.0, s * gx))
        # Shut against the floor, with no gap over it.
        box(leaf, x0, x1, fy - 0.3, fy, z - half, z + half, FP, top=True, bottom=True)
        for dz in np.arange(-half + 2.0, half - 1.0, 4.0):
            box(leaf, x0, x1, fy - 0.45, fy - 0.3, z + dz - 0.15, z + dz + 0.15, FS, bottom=True)
        out += [leaf, (s * gx, fy - 0.15, z)]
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
GALLERY_HEAD = 0.5     # how far the wall's head stands up into the envelope, out of sight
# The original's windows in metres, set from its skins zep_russ_skin2 and zep_russ_skin3
# (docs/formats/zeppelin-classes.md, "Evidence & limits").
WINDOW = (1.5, 2.39)       # a gallery pane's width and its pitch along the wall
WINDOW_ROW = (1.83, 0.75)  # the gallery's rows of glass: their pitch up the wall and the glass's height
GALLERY_FLOORS = 4         # the floors of glass a gallery wall holds, as the Workers' Voyage's skin does; plate above
GALLERY_SILL = 0.6         # the steel sill along a gallery wall's foot, the first floor's frame standing on it
GALLERY_SKIN = 24.0        # metres up the wall gallery_skin paints, more than any gallery wall stands
BRIDGE = (2.2, 1.0)        # the bow glass's rows: their pitch and the glass's height
BRIDGE_ROWS = 2            # how many rows of glass the bow skin holds over the bridge's band
BRIDGE_PANE = (2.5, 2.8)   # a bridge pane's width and its pitch across a face: the bow skin's pane, a frame either side
# A floor band's height and how far it stands proud: the pirate gondola's floors step 0.5 m apart, here as a band
# two frames tall, so a wall of windows reads as storeys.
LEDGE = (0.3, 0.5)
# Each end as (its length, a share of the gallery's, and (share of that length from the end, width share, depth share)
# stations). The bow is measured off the original and closes to an edge under the envelope. The stern keeps the original's
# curve from the full section and carries it on until it too closes to an edge under the envelope, where the original ends in
# a blunt face.
GALLERY_BOW = (0.117, ((0.0, 0.03, 0.24), (0.03, 0.12, 0.37), (0.15, 0.43, 0.59), (0.27, 0.61, 0.72), (0.51, 0.85, 0.895), (1.0, 1.0, 1.0)))
GALLERY_STERN = (0.19, ((0.0, 0.03, 0.24), (0.03, 0.1, 0.28), (0.1, 0.22, 0.35), (0.2, 0.4, 0.45), (0.33, 0.6, 0.55), (0.47, 0.78, 0.62),
                        (0.6, 0.97, 0.62), (0.69, 0.98, 0.82), (0.84, 0.99, 0.95), (1.0, 1.0, 1.0)))
# The floor's two door leaves as (first ring point, last ring point, hinge point, side): keel to hinge, hinged on the lower
# chamfer where the original's bay doors are.
GALLERY_FLOOR = ((4, 6, 4, 1), (6, 8, 8, -1))
GALLERY_HINGE = GALLERY[4]
# The bow's bridge glazed down from its wall round its chamfers almost to the keel, after the Macon's, over this stretch of
# the bow (shares from its tip), facing down and ahead.
GALLERY_CHIN = ((1, 2, 3, 4, 7, 8, 9, 10), (0.15, 0.85))
GALLERY_RIB = (12.0, 0.35, 0.06)   # the body's frames: their pitch along it, their width and how far they stand proud


def gallery_ring(H, x, y1, h, z, fw=1.0, fd=1.0):
    """The gallery's section at z, starboard wall top round the keel to port's: x its half-width, y1 its top, h its
    depth, drawn in to fw of its width and fd of its depth where it closes toward an end."""
    wd = GALLERY[1][1]
    pts = []
    for xs, d in GALLERY + tuple((-xs, d) for xs, d in GALLERY[-2::-1]):
        px = xs * x * fw
        depth = d * h if d <= wd else (wd + (d - wd) * (fd - wd) / (1.0 - wd)) * h
        pts.append(V((px, H.under(px, z) + GALLERY_HEAD if d == 0 else y1 - depth, z)))
    return pts


def gallery(m, H, x, y0, y1, z0, z1, decks, doors=()):
    """A gallery x either side of the middle, from its floor y0 to its top y1 and from z0 to z1, into m. decks are (z0, z1)
    stretches whose wall wears its floors of windows painted; where one holds the bow, the bow's wall is its bridge.
    doors are (z0, z1) stretches of the full section whose floor is left open; returns each one's hull_door leaves."""
    h = y1 - y0
    bow, stern = GALLERY_BOW[0] * (z1 - z0), GALLERY_STERN[0] * (z1 - z0)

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
        chin = bridge and GALLERY_CHIN[1][0] < (zm - z0) / bow < GALLERY_CHIN[1][1]
        # A face is wound outward from its own section's middle, which rises as an end narrows, and forward or aft
        # along a taper: measured from the full section's middle, the narrowed keel would face in and be culled.
        cy = y1 - 0.4 * h * form(zm)[1]
        dz = -h if zm < z0 + bow else h if zm > z1 - stern else 0.0
        for i in range(n - 1):
            if i in shut and any(d0 <= zm <= d1 for d0, d1 in doors):
                continue
            q = [a[i], a[i + 1], b[i + 1], b[i]]
            plated = i in (0, n - 2) and on_deck(zm)
            k = PL if plated or chin and i in GALLERY_CHIN[0] else CV
            mx, my = (q[0][0] + q[1][0]) / 2, (q[0][1] + q[1][1]) / 2
            out = V((mx - centre[0], my - cy, dz))
            foot, top = (1, 0) if i == 0 else (i, i + 1)
            if plated:
                # The deck's floors are painted on its wall, counted up from its foot, and carry on round the bow's and
                # the stern's taper, where each face fits its own panes.
                tall = min(np.linalg.norm(a[top] - a[foot]), np.linalg.norm(b[top] - b[foot])) - GALLERY_HEAD
                straight = form(zm)[0] >= 0.98 and not bridge
                anchor = V((0.0, 0.0, next(d0 for d0, d1 in decks if d0 <= zm <= d1))) if straight else None
                floors = len(gallery_floors(tall))
                if floors and gallery_wall(m, q, out, a[foot], floors, ((a[foot] + a[top]) / 2, (b[foot] + b[top]) / 2), anchor):
                    continue
            poly(m, q, k, out)
            if chin and i in GALLERY_CHIN[0]:
                # One row of the bow skin's glass on each face of the chin.
                glass_rows(m, a[i], a[i + 1], b[i], b[i + 1], out, bridge_shares(np.linalg.norm(a[i + 1] - a[i]), 1), BRIDGE_PANE)
        if bridge and za > z0:
            # The bridge's mullions, one at each ring across the bow's wall.
            for i in (0, n - 1):
                beam(m, a[1 if i == 0 else n - 2], a[i], ST, 0.3)
    # Each end face starts at the keel: a face is wound by its first corner, and the wall's foot is a reflex one.
    k = n // 2
    poly(m, rings[0][k:] + rings[0][:k], CV, (0, 0, -1))
    poly(m, rings[-1][k:] + rings[-1][:k], CV, (0, 0, 1))
    # Frames across the body under the wall and a stringer along each chamfer, in the canvas a tone darker, so a new
    # hull's one colour still shows its girders and the eye can judge its distance.
    # They run on round the ends, each following the skin as it narrows, but not across the chin's glass.
    pitch, rw, proud = GALLERY_RIB
    lo, hi = 1, n - 2
    glazed = lambda z: on_deck(z) and GALLERY_CHIN[1][0] < (z - z0) / bow < GALLERY_CHIN[1][1]
    mid_of = lambda z: V((centre[0], y1 - 0.4 * h * form(z)[1], 0.0))
    first = z0 + bow + pitch / 2 - pitch * math.ceil(bow / pitch)
    for z in np.arange(first, z1 - 1.0, pitch):
        if z < z0 + 1.0 or glazed(z):
            continue
        ra, rb, c = ring(z - rw), ring(z + rw), mid_of(z)
        for i in range(lo, hi):
            if i in shut and any(d0 - rw <= z <= d1 + rw for d0, d1 in doors):
                continue
            o = V(((ra[i][0] + ra[i + 1][0]) / 2 - c[0], (ra[i][1] + ra[i + 1][1]) / 2 - c[1], 0.0))
            o = o / np.linalg.norm(o) * proud
            poly(m, [ra[i] + o, ra[i + 1] + o, rb[i + 1] + o, rb[i] + o], TP, o)
    for i in (2, 3, n - 4, n - 3):
        runs = [(zs[1], zs[-2])]
        for d0, d1 in doors if i in shut or i - 1 in shut else ():
            runs = [(a, b) for p_, q_ in runs for a, b in ((p_, min(q_, d0)), (max(p_, d1), q_)) if b > a]
        for a, b in runs:
            # Segment by segment through the rings, so the stringer follows each end's taper.
            cuts = [a] + [z for z in zs if a < z < b] + [b]
            for za, zb in zip(cuts, cuts[1:]):
                if glazed((za + zb) / 2):
                    continue
                pa, pb, c = ring(za)[i], ring(zb)[i], mid_of((za + zb) / 2)
                o = V((pa[0] - c[0], pa[1] - c[1], 0.0))
                o = o / np.linalg.norm(o)
                side = np.cross(o, V((0, 0, 1))) * rw
                poly(m, [pa + o * proud - side, pb + o * proud - side, pb + o * proud + side, pa + o * proud + side], TP, o)
    return [hull_door(ring, d0, d1, GALLERY_FLOOR, centre) for d0, d1 in doors]


# ---- a hull door: a stretch of a lofted hull's own skin, cut out and hung on a hinge along one edge, so it is shut flush
# in the hull's shape and canvas and opens as a hangar bay's leaves do. The dark well behind it closes the opening.

DOOR_T = 0.3               # a leaf's thickness, its inside plated
DOOR_SWING = (1.5, 90.0)   # a door opens this many degrees over this many seconds, before the part behind it moves
DOOR_LINE = 0.3            # the dark line round a leaf's outer face, so a shut door reads in the skin


def hull_door(ring, za, zb, leaves, centre, k=CV):
    """The leaves of a door in a hull lofted through ring(z), over za to zb: per leaf (first, last, hinge, side), the
    hull's faces from ring point first to last, k outside, edged by a dark line in the same plane, and plate DOOR_T inside.
    Returns (mesh, hinge, side) per leaf: the hinge on its ring point midway along, side +1 for a leaf that swings down to
    starboard about it."""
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
            # The line is dark, not canvas, so the owner's paint leaves it: across both ends, and along the leaf's two edges.
            at_ = lambda s, t: a[i] + (a[i + 1] - a[i]) * s + (b[i] - a[i]) * t + (b[i + 1] - a[i + 1] - b[i] + a[i]) * s * t
            t0 = DOOR_LINE / (zb - za)
            span = np.linalg.norm(a[i + 1] - a[i])
            s0 = min(0.4, DOOR_LINE / span) if i == first else 0.0
            s1 = 1.0 - min(0.4, DOOR_LINE / span) if i == last - 1 else 1.0
            for (u0, u1, v0, v1), kk in (((s0, s1, t0, 1 - t0), k), ((0, 1, 0, t0), DK), ((0, 1, 1 - t0, 1), DK),
                                         ((0, s0, t0, 1 - t0), DK), ((s1, 1, t0, 1 - t0), DK)):
                if u1 > u0:
                    poly(leaf, [at_(u0, v0), at_(u1, v0), at_(u1, v1), at_(u0, v1)], kk, o)
            poly(leaf, [ai[i], ai[i + 1], bi[i + 1], bi[i]], ST, -o)
            poly(leaf, [a[i], a[i + 1], ai[i + 1], ai[i]], ST, (0, 0, -1))
            poly(leaf, [b[i], b[i + 1], bi[i + 1], bi[i]], ST, (0, 0, 1))
        for i, j in ((first, first + 1), (last, last - 1)):
            poly(leaf, [a[i], b[i], bi[i], ai[i]], ST, a[i] - a[j])
        out.append((leaf, (a[at][0], a[at][1], (za + zb) / 2), side))
    return out


def door_well(ring, za, zb, first, last, top, axis=1):
    """The dark well behind a door over za to zb in a hull lofted through ring(z): walls in from ring points first and last
    to top along axis (1, up, for a door in a floor; 0, across, for one in a wall), its two ends and its back, each facing
    in, so an open door shows no inside of the hull."""
    m = Mesh()
    za, zb = za + 0.05, zb - 0.05

    def to(p, z):
        q = [p[0], p[1], z]
        q[axis] = top
        return V(q)

    for z, o in ((za, 1), (zb, -1)):
        r = ring(z)[first:last + 1]
        # Started at a top corner: a flat floor's ring points lie in a line, and from them poly() cannot wind the face.
        poly(m, [to(r[0], z)] + r + [to(r[-1], z)], DK, (0, 0, o))
    p0, p1 = ring(za)[first], ring(za)[last]
    for p in (p0, p1):
        n = [0.0, 0.0, 0.0]
        n[1 - axis] = (p0[1 - axis] + p1[1 - axis]) / 2 - p[1 - axis]
        poly(m, [(p[0], p[1], za), (p[0], p[1], zb), to(p, zb), to(p, za)], DK, n)
    n = [0.0, 0.0, 0.0]
    n[axis] = 1.0 if p0[axis] > top else -1.0
    poly(m, [to(p0, za), to(p1, za), to(p1, zb), to(p0, zb)], DK, n)
    return m


def door_motion(o, name, hinge_at, side, hold=0.0):
    """Hinges a door leaf and keys it into the action name of the part behind it: open from 0 s to hold, while that part
    moves, then shut over DOOR_SWING. Played backward, the door opens before the part comes out."""
    if hinge_at is not None:
        hinge(o, hinge_at)
    seconds, angle = DOOR_SWING
    open_ = (0.0, 0.0, angle * side)
    action(o, name, "rotation", [(0.0, open_), (hold, open_), (hold + seconds, (0.0, 0.0, 0.0))])


def open_box(m, x, y0, y1, z0, z1, floor, walls):
    """A plated car's straight stretch as box() draws it, with its floor open over each floor door (z0, z1) and each wall
    open over each wall door (leaf, flank, z0, z1, bottom, top)."""
    def runs(a, b, cuts):
        out, at = [], a
        for c0, c1 in sorted(cuts):
            out.append((at, c0))
            at = c1
        return [(p, q) for p, q in out + [(at, b)] if q > p]

    for z, o in ((z0, -1), (z1, 1)):
        poly(m, [(-x, y0, z), (x, y0, z), (x, y1, z), (-x, y1, z)], PL, (0, 0, o))
    poly(m, [(-x, y1, z0), (x, y1, z0), (x, y1, z1), (-x, y1, z1)], PL, (0, 1, 0))
    for a, b in runs(z0, z1, floor):
        poly(m, [(-x, y0, a), (x, y0, a), (x, y0, b), (-x, y0, b)], PL, (0, -1, 0))
    for s in (-1, 1):
        holes = [(d0, d1, yb, yt) for _, f, d0, d1, yb, yt in walls if f == s]
        quad = lambda a, b, ya, yb: poly(m, [(s * x, ya, a), (s * x, ya, b), (s * x, yb, b), (s * x, yb, a)], PL, (s, 0, 0))
        for a, b in runs(z0, z1, [h[:2] for h in holes]):
            quad(a, b, y0, y1)
        for d0, d1, yb, yt in holes:
            quad(d0, d1, y0, yb)
            quad(d0, d1, yt, y1)


def wall_door(m, x, flank, door):
    """A side crane's door (z0, z1, bottom, top) in the flank (+1 starboard) wall of a plated car x out from the middle,
    and the dark well behind it into m. Returns the leaf as hull_door gives it: it hangs on its foot and swings out and
    down to lie level, the jib passing over it."""
    d0, d1, yb, yt = door
    ring = lambda z: [V((flank * x, yb, z)), V((flank * x, yt, z))]
    K.put(m, door_well(ring, d0, d1, 0, 1, flank * side_back(x), axis=0))
    return hull_door(ring, d0, d1, ((0, 1, 0, -flank),), (flank * (x - 50.0), (yb + yt) / 2), PL)[0]


# ---- a plain car's ends. A car's windows are a band from half to four fifths of its height up its walls; the ends carry
# the same band round to the front, so the bridge looks ahead.

CAR_BAND = (0.5, 0.8)   # the window band's foot and head, shares of the car's height over its floor
CAR_FRAME = 0.15        # the steel frame showing round a pane
CAR_RAIL = 0.6          # the rail along a car's walls at its floor, how high it stands


def taper_windows(m, x, y0, y1, za, z0, f, pane=2.2):
    """Panes round the forward taper taper_box draws from za to the end at z0, drawn in to f: along both slanted walls
    and across the end, in rows on a steel frame, the band following the taper as it narrows."""
    h, cy = y1 - y0, (y0 + y1) / 2

    def at(s, t, v):
        """A point on the flank s wall at t along the taper (0 at za) and v up the car's height, as the taper draws in."""
        return V((s * x * (1 + (f[0] - 1) * t), cy + (y0 + v * h - cy) * (1 + (f[1] - 1) * t), za + (z0 - za) * t))

    v0, v1 = CAR_BAND
    for s in (-1, 1):
        n = np.cross(at(s, 1, 0) - at(s, 0, 0), at(s, 0, 1) - at(s, 0, 0))
        n = n / np.linalg.norm(n) * (1 if n[0] * s > 0 else -1)
        slant = np.linalg.norm(at(s, 1, 0.65) - at(s, 0, 0.65))
        count = max(1, int(round(slant / pane)))
        for i in range(count):
            a0, a1, b0, b1 = at(s, i / count, v0), at(s, i / count, v1), at(s, (i + 1) / count, v0), at(s, (i + 1) / count, v1)
            glass_rows(m, a0, a1, b0, b1, n, bridge_shares(np.linalg.norm(a1 - a0), BRIDGE_ROWS), WINDOW)
    # Across the end: the band at the end's own height, split into panes by the frame.
    half = x * f[0]
    count = max(1, int(round(2 * half / pane)))
    yb, yt = at(1, 1, v0)[1], at(1, 1, v1)[1]
    K.face_on(m, (0.0, yb, z0), (0, 0, -1), -half + 0.05, half - 0.05, -CAR_FRAME, yt - yb + CAR_FRAME, ST, lift=0.02)
    for i in range(count):
        u0, u1 = -half + 2 * half * (i + 0.08) / count, -half + 2 * half * (i + 0.92) / count
        window_rows(m, (0.0, yb, z0), (0, 0, -1), max(u0, -half + CAR_FRAME), min(u1, half - CAR_FRAME), 0.0, yt - yb)


def window_rows(m, c, out, u0, u1, v0, v1):
    """Floors of panes on a wall face about c (as face_on) over u0 to u1 and v0 to v1: bridge_rows' rows up it and
    WINDOW's panes across it, each in its frame, with a floor band between floors."""
    rows = [(v0 + g0, v0 + g1) for g0, g1 in bridge_rows(v1 - v0, BRIDGE_ROWS)]
    u = K.frame_of(out)[0]
    for p0, p1 in panes(u1 - u0, WINDOW):
        car_windows(m, V(c) + u * (u0 + (p0 + p1) / 2), out, -(p1 - p0) / 2, (p1 - p0) / 2, rows)
    for lo, hi in ledges(rows):
        K.obox(m, c, out, u0, u1, lo, hi, 0, LEDGE[1], ST)


def car_windows(m, c, out, u0, u1, rows):
    """A column of panes on a flat wall about c (as face_on), u0 to u1 across, one at each of rows ((glass foot, glass
    head) up the wall), each in a steel frame CAR_FRAME round it."""
    for g0, g1 in rows:
        K.face_on(m, c, out, u0 - CAR_FRAME, u1 + CAR_FRAME, g0 - CAR_FRAME, g1 + CAR_FRAME, ST, lift=0.02)
        K.face_on(m, c, out, u0, u1, g0, g1, GL, lift=0.04)


def car_floors(h):
    """A car's floors of windows up its flat wall h tall, as (glass foot, glass head) over its floor, the top one first:
    the band's row (bridge_rows) and under it as many more at BRIDGE's pitch as keep a floor band over the rail."""
    v0, v1 = CAR_BAND[0] * h, CAR_BAND[1] * h
    rows = [(v0 + g0, v0 + g1) for g0, g1 in bridge_rows(v1 - v0, 1)]
    while rows[-1][0] - BRIDGE[0] - CAR_FRAME > CAR_RAIL + LEDGE[0]:
        rows.append(tuple(g - BRIDGE[0] for g in rows[-1]))
    return rows


def gallery_floors(tall):
    """Up a gallery's wall tall metres over its foot, its floors at WINDOW_ROW's pitch, as (glass foot, glass head):
    the first framed on the sill, at most GALLERY_FLOORS of them and none nearer than 1 m to the head. Each counts from
    the foot, which stands at one height on every ring, so the rows run level along a wall whose head follows the envelope."""
    row, glass = WINDOW_ROW
    return [(v, v + glass) for v in np.arange(GALLERY_SILL + CAR_FRAME, tall - 1.0 - glass, row)][:GALLERY_FLOORS]


def gallery_skin(plate, steel, glass):
    """hull_gallery's picture, linear, row 0 at the bottom: one WINDOW pitch across and GALLERY_SKIN metres up, once
    for each count of floors from one to GALLERY_FLOORS, stacked from the bottom. Each holds that many of
    gallery_floors' rows over the GALLERY_SILL, a pane in a CAR_FRAME steel frame centred across, and a LEDGE band
    between two floors, on plain plate."""
    (w, pitch), tall = WINDOW, GALLERY_SKIN
    density = 40  # texels a metre: a frame 6 across, finer than the near atlas samples it
    cols, lines = int(round(pitch * density)), int(round(tall * density))
    across = np.abs((np.arange(cols) + 0.5) / cols - 0.5) * pitch
    v = (np.arange(lines) + 0.5) / lines * tall
    out = []
    for count in range(1, GALLERY_FLOORS + 1):
        rows = gallery_floors(tall)[:count]
        img = np.ones((lines, cols, 3)) * plate
        img[v <= GALLERY_SILL] = steel
        for lo, hi in ledges(rows):
            img[(v >= lo) & (v <= hi)] = steel
        for g0, g1 in rows:
            for half, (f0, f1), k in ((w / 2 + CAR_FRAME, (g0 - CAR_FRAME, g1 + CAR_FRAME), steel), (w / 2, (g0, g1), glass)):
                img[np.ix_((v >= f0) & (v <= f1), across <= half)] = k
        out.append(img)
    return np.concatenate(out)


def gallery_wall(m, q, out, foot, floors, edges, anchor=None):
    """Face q of a gallery's wall in hull_gallery, facing out, with floors of its windows painted counted up from foot.
    Along a deck's straight wall the panes keep WINDOW's pitch from anchor, the deck's start; round the bow each face
    takes as many as panes fits between its two edges' middles. False, drawing nothing, where none fits."""
    pts = [V(p) for p in q]
    n = sum(np.cross(pts[j], pts[(j + 1) % 4]) for j in range(4))
    n = n / np.linalg.norm(n) * (1 if np.dot(n, out) > 0 else -1)
    u = np.cross(UP, n)
    u = u / np.linalg.norm(u)
    w = np.cross(n, u)
    if anchor is None:
        e0, e1 = sorted(float(np.dot(e, u)) for e in edges)
        cols = panes(e1 - e0, WINDOW)
        if not cols:
            return False
        ref, slot = e0, (e1 - e0) / len(cols)
    else:
        ref, slot = float(np.dot(anchor, u)), WINDOW[1]
    # v picks the skin's stack with this face's count of floors, so none is cut by the envelope above it.
    uvs = [((np.dot(p, u) - ref) / slot, (floors - 1 + np.dot(p - foot, w) / GALLERY_SKIN) / GALLERY_FLOORS) for p in pts]
    m.face(pts, uvs, GW, n)
    return True


def ledges(rows, metre=1.0):
    """The floor bands between rows of glass ((foot, head), in either order up a face, in units of metre metres): (foot,
    head) of each, LEDGE[0] tall, midway between one row's frame and the next's."""
    rows, half = sorted(rows), LEDGE[0] / 2 / metre
    return [((h0 + l0) / 2 - half, (h0 + l0) / 2 + half) for (_, h0), (l0, _) in zip(rows, rows[1:])]


def ledge(m, p0, p1, q0, q1, n):
    """A floor band standing LEDGE[1] proud of a face, facing n: its front over the strip from p0 p1 (its foot) to q0 q1
    (its head), and its top and underside back to the face."""
    o, up = n * LEDGE[1], (q0 + q1) / 2 - (p0 + p1) / 2
    poly(m, [p0 + o, p1 + o, q1 + o, q0 + o], ST, n)
    poly(m, [q0, q1, q1 + o, q0 + o], ST, up)
    poly(m, [p0, p1, p1 + o, p0 + o], ST, -up)


def panes(width, pane):
    """Across a face width metres, each pane's (start, end) of pane's (width, pitch): one to a slot of about the pitch,
    centred, and never closer than two frames to the next; none where a slot is too narrow for one."""
    w, pitch = pane
    cols = max(1, int(round(width / pitch)))
    slot = width / cols
    g = min(w, slot - 2 * CAR_FRAME)
    if g < 0.3:
        return []
    return [((c + 0.5) * slot - g / 2, (c + 0.5) * slot + g / 2) for c in range(cols)]


# A front car's nose glazed after the Macon's control car: its panes' foot over the floor as a share of the car's height,
# and the share of the taper's underside glazed back from the end, so the bridge sees down without a box under it.
MACON = (0.1, 0.6)


def glazing(m, P, n, ta, tb, va, vb, cols, count=BRIDGE_ROWS):
    """Panes in cols columns over the face P(t, v) from (ta, va) to (tb, vb), facing n: at most count rows of BRIDGE's
    glass at its pitch, centred up the face, each row on a steel backing whose strips between the panes are mullions,
    and a floor band between rows."""
    q = lambda t, v, lift: P(t, v) + n * lift
    tall = np.linalg.norm(P((ta + tb) / 2, vb) - P((ta + tb) / 2, va))
    rows = bridge_rows(tall, count)
    share = lambda d: va + (vb - va) * d / tall
    for g0, g1 in rows:
        f0, f1, v0, v1 = (share(d) for d in (max(0.0, g0 - CAR_FRAME), min(tall, g1 + CAR_FRAME), g0, g1))
        poly(m, [q(ta, f0, 0.02), q(tb, f0, 0.02), q(tb, f1, 0.02), q(ta, f1, 0.02)], ST, n)
        for c in range(cols):
            t0, t1 = ta + (tb - ta) * (c + 0.07) / cols, ta + (tb - ta) * (c + 0.93) / cols
            poly(m, [q(t0, v0, 0.04), q(t1, v0, 0.04), q(t1, v1, 0.04), q(t0, v1, 0.04)], GL, n)
    for lo, hi in ledges(rows):
        ledge(m, q(ta, share(lo), 0), q(tb, share(lo), 0), q(ta, share(hi), 0), q(tb, share(hi), 0), n)


def bridge_rows(tall, count):
    """Up a face tall metres, at most count rows of BRIDGE's glass at its pitch, centred: (glass foot, glass head) in
    metres up it."""
    pitch, glass = BRIDGE
    rows = max(1, min(count, int(tall // pitch)))
    step = min(pitch, tall / rows)
    glass, foot = min(glass, 0.6 * step), (tall - rows * step) / 2
    return [(foot + (r + 0.5) * step - glass / 2, foot + (r + 0.5) * step + glass / 2) for r in range(rows)]


def bridge_shares(tall, count):
    """bridge_rows as shares of the face's height, so a row keeps its place up a face whose edges differ in length."""
    return [(g0 / tall, g1 / tall) for g0, g1 in bridge_rows(tall, count)]


def glass_rows(m, a0, a1, b0, b1, hint, rows, pane):
    """Rows of glass across a face whose edges a0 to a1 and b0 to b1 run up it, facing hint: each row ((foot, head) as
    shares of each edge) a steel frame laid over the face's own plate holding pane's panes across it, with a floor band
    between rows."""
    a0, a1, b0, b1 = (V(p) for p in (a0, a1, b0, b1))
    n = np.cross(a1 - a0, b0 - a0)
    n = n / np.linalg.norm(n) * (1 if np.dot(n, hint) > 0 else -1)
    la, lb = np.linalg.norm(a1 - a0), np.linalg.norm(b1 - b0)

    def at(d, t, lift):
        pa, pb = a0 + (a1 - a0) * d, b0 + (b1 - b0) * d
        return pa + (pb - pa) * t + n * lift

    # The share of an edge a metre takes on average, a row's unit.
    unit = 2.0 / (la + lb)
    width = np.linalg.norm(at(0.5, 1, 0) - at(0.5, 0, 0))
    frame = CAR_FRAME * unit
    for g0, g1 in rows:
        for (d0, d1), spans, k, lift in (((g0 - frame, g1 + frame), [(0.0, width)], ST, 0.03), ((g0, g1), panes(width, pane), GL, 0.06)):
            for t0, t1 in spans:
                poly(m, [at(d0, t0 / width, lift), at(d0, t1 / width, lift), at(d1, t1 / width, lift), at(d1, t0 / width, lift)], k, n)
    for lo, hi in ledges(rows, 1.0 / unit):
        ledge(m, at(lo, 0, 0), at(lo, 1, 0), at(hi, 0, 0), at(hi, 1, 0), n)


def macon_nose(m, x, y0, y1, za, z0, f, pane=2.2):
    """A front car's glazed nose over the taper taper_box draws from za to the end at z0, drawn in to f: tall panes round
    both slanted walls and across the end from MACON[0] of the height to the band's head, split by a rail at the band's
    foot, and the taper's underside glazed over its forward MACON[1], leaning down and ahead."""
    h, cy = y1 - y0, (y0 + y1) / 2

    def at(s, t, v):
        return V((s * x * (1 + (f[0] - 1) * t), cy + (y0 + v * h - cy) * (1 + (f[1] - 1) * t), za + (z0 - za) * t))

    va, vb = MACON[0], CAR_BAND[1]
    for s in (-1, 1):
        n = np.cross(at(s, 1, 0) - at(s, 0, 0), at(s, 0, 1) - at(s, 0, 0))
        n = n / np.linalg.norm(n) * (1 if n[0] * s > 0 else -1)
        cols = max(1, int(round(np.linalg.norm(at(s, 1, 0.5) - at(s, 0, 0.5)) / pane)))
        glazing(m, lambda t, v, s=s: at(s, t, v), n, 0.02, 0.98, va, vb, cols)
    half = x * f[0]
    end = lambda u, v: V((u * half, at(1, 1, v)[1], z0))
    glazing(m, end, V((0.0, 0.0, -1.0)), -0.97, 0.97, va, vb, max(1, int(round(2 * half / pane))))
    under = lambda u, t: V((u * at(1, t, 0)[0], at(1, t, 0)[1], at(1, t, 0)[2]))
    n = np.cross(under(1, 1) - under(-1, 1), under(0, 1) - under(0, 0))
    n = n / np.linalg.norm(n) * (1 if n[1] < 0 else -1)
    glazing(m, under, n, -0.9, 0.9, 1.0 - MACON[1], 0.97, max(1, int(round(2 * x * (1 + f[0]) / 2 / pane))), 1)


# A streamlined car's section: flat on top, its walls straight down to a knuckle KNUCKLE of its depth under the top, and
# under that a bottom that is square where the end meets the car's straight stretch and rounds as the end closes, through
# CURVE (degrees from the wall to the keel).
KNUCKLE = 0.55
CURVE = (15.0, 30.0, 45.0, 60.0, 75.0)


def car_section(a, yb, yk, yt, z, w, walls):
    """The section a either side of the middle from yb up to yt at z, its knuckle at yk, rounded by w (0 square, 1 round),
    with a point up each wall at each height of walls (between the knuckle and the top, highest first): starboard's top
    round the keel to port's."""
    side = [(a, yt)] + [(a, y) for y in walls] + [(a, yk)]
    for phi in np.radians(CURVE):
        square = (a * min(1.0, 1.0 / math.tan(phi)), yk - (yk - yb) * min(1.0, math.tan(phi)))
        round_ = (a * math.cos(phi), yk - (yk - yb) * math.sin(phi))
        side.append(tuple(sq + (ro - sq) * w for sq, ro in zip(square, round_)))
    return [V((px, py, z)) for px, py in side + [(0.0, yb)] + [(-px, py) for px, py in side[::-1]]]


STREAM_CHIN = (3, 9, 1)   # the nose's rings a bridge's glazing spans down its curve, and the faces either side of the keel left plated


def streamlined_ends(m, x, y0, y1, z0, za, zb, z1, roof, chin=False):
    """A streamlined car's ends either side of its straight stretch za to zb, x either side of the middle and from y0 to
    y1, into m: a rounded nose to z0, glazed round its front in the walls' window band, and a faired tail to z1 whose keel
    sweeps up to its flat top. The tail's top rises to roof(z), the envelope's underside, where that is over y1, so the
    tail closes on a rising envelope; the nose's top stays level, as the straight stretch's does. With chin, the nose is
    glazed from the band down round its curve almost to the keel, after the Macon's, so the bridge looks down and ahead."""
    h = y1 - y0
    yk = y1 - KNUCKLE * h
    band = [y0 + v * h for v in CAR_BAND[::-1]]
    nose_u = (0.0, 0.1, 0.22, 0.35, 0.5, 0.64, 0.76, 0.86, 0.93, 0.975, 1.0)
    tail_u = (0.0, 0.1, 0.22, 0.36, 0.5, 0.64, 0.77, 0.88, 0.96, 1.0)
    # The nose in plan an ellipse, its keel rising to a short stem under the band; the tail drawn in to a thin edge.
    nose = []
    for u in nose_u:
        z = za - (za - z0) * u
        nose.append(car_section(x * max(0.04, math.sqrt(1 - u * u)), y0 + (yk - 0.04 * h - y0) * u ** 1.6, yk, y1, z, min(1.0, u / 0.3), band))
    tail = []
    for u in tail_u:
        z, d = zb + (z1 - zb) * u, h * (1 - 0.93 * u ** 1.25)
        yt = y1 + max(0.0, roof(z) - y1) * min(1.0, u / 0.3)
        ykt = yt - KNUCKLE * d
        tail.append(car_section(x * max(0.05, 1 - u ** 1.5), yt - d, ykt, yt, z, min(1.0, u / 0.25), [ykt + (b - yk) * d / h for b in band]))
    n = len(nose[0])
    band = {1, n - 3}   # the faces from each wall's band head to its foot, starboard and port
    r0, r1, wide = STREAM_CHIN
    keel = set(range(2, n - 3)) - set(range(n // 2 - wide, n // 2 + wide)) if chin else set()
    for rings, dz, glazed in ((nose, -1.0, True), (tail, 1.0, False)):
        for r, (a, b) in enumerate(zip(rings, rings[1:])):
            for i in range(n):
                j = (i + 1) % n
                q = [a[i], a[j], b[j], b[i]]
                mid = sum(q) / 4
                yc = (a[0][1] + a[n // 2][1]) / 2
                lit = glazed and (i in band or (i in keel and r0 <= r < r1))
                poly(m, q, PL, V((mid[0], mid[1] - yc, 0.5 * dz)))
                if lit:
                    glass_rows(m, a[i], a[j], b[i], b[j], V((mid[0], mid[1] - yc, 0.5 * dz)), bridge_shares(np.linalg.norm(a[j] - a[i]), BRIDGE_ROWS if i in band else 1), BRIDGE_PANE)
        poly(m, rings[-1], PL, (0, 0, dz))
    # The band's frame: its head and foot along each wall, and a mullion at every ring of the nose.
    for i in band:
        for a, b in zip(nose, nose[1:]):
            for p in (i, i + 1):
                beam(m, a[p], b[p], ST, 0.12)
        for r in nose[1:-1]:
            beam(m, r[i], r[i + 1], ST, 0.14)


# ---- the freight gondola: a deck slung under the envelope on braced A-frames, a control car under its fore end, and
# loads standing on it. Any class takes one, as a gondola of the form "freight".

FREIGHT_DECK = 1.2              # the deck's thickness, its underside the gondola's floor
FREIGHT_CAR = (24.0, 4.6, 5.0)  # the control car under the deck: its length, its depth, and how far aft of the deck's fore end it starts
FREIGHT_BAY = 20.0              # an A-frame's pitch along the deck
TANK = (20.0, 3.5)              # a tank's length and the gap to the next


def freight_car(y0, z0):
    """The control car's (bottom, top, fore end, aft end) under a freight deck whose underside is y0 and fore end z0."""
    return y0 - FREIGHT_CAR[1], y0, z0 + FREIGHT_CAR[2], z0 + FREIGHT_CAR[2] + FREIGHT_CAR[0]


def freight_legs(H, x, y0, z0, z1, loads):
    """Each A-frame's two legs, (foot, head) fore and aft, a frame a bay a side but where a shed stands."""
    top = y0 + FREIGHT_DECK
    sheds = [(a, b) for kind, a, b in loads if kind in ("shed", "room")]
    frames, out = int((z1 - z0) / FREIGHT_BAY), []
    for i in range(frames):
        z = z0 + (z1 - z0) * (i + 0.5) / frames
        if any(a - 6.8 < z < b + 6.8 for a, b in sheds):
            continue
        for s in (-1, 1):
            foot, head = s * (x - 0.4), s * min(x + 2.5, 0.7 * H.RX * H.prof(z))
            yh = H.under(head, z) + 0.5
            out.append([(V((foot, top, z + d * 6.6)), V((head, yh, z + d * 2.2))) for d in (-1, 1)])
    return out


def freight_cab(m, w, yb, yt, za, zb, nose=5.0):
    """The control car's plates: a box drawn in at both ends."""
    box(m, -w, w, yb, yt, za + nose, zb - nose, PL, top=False, bottom=True)
    taper_box(m, w, yb, yt, za + nose, za, (0.6, 0.75), PL)
    taper_box(m, w, yb, yt, zb - nose, zb, (0.6, 0.75), PL)


def freight_car_shell(m, x, y0, z0):
    """A freight deck's control car: plated, drawn in at both ends, glazed round its front."""
    yb, yt, za, zb = freight_car(y0, z0)
    w, nose, h = 0.62 * x, 5.0, yt - yb
    freight_cab(m, w, yb, yt, za, zb, nose)
    macon_nose(m, w, yb, yt, za + nose, za, (0.6, 0.75))
    for s in (-1, 1):
        for z in np.arange(za + nose + WINDOW[1] / 2, zb - nose - 1.0, WINDOW[1]):
            car_windows(m, (s * w, yb, z), (s, 0, 0), -WINDOW[0] / 2, WINDOW[0] / 2, car_floors(h))


def tanks(a, b, x, top, y1):
    """The tanks lashed end to end from a to b on a freight deck at top: (middle's height, radius, fore ends)."""
    n, r = int((b - a + TANK[1]) / (TANK[0] + TANK[1])), min(x - 0.6, 0.46 * (y1 - top))
    return top + 0.35 + r, r, [a + ((b - a) - n * TANK[0] - (n - 1) * TANK[1]) / 2 + i * (TANK[0] + TANK[1]) for i in range(n)]


def tank(m, y, r, za, k, cap=ST):
    """One tank's shell: a cylinder with a cone at each end."""
    zb, cone = za + TANK[0], 0.75 * r
    tube(m, 0.0, y, za, za + cone, 0.35 * r, r, k, 14, cap0=cap)
    tube(m, 0.0, y, za + cone, zb - cone, r, r, k, 14)
    tube(m, 0.0, y, zb - cone, zb, r, 0.35 * r, k, 14, cap1=cap)


def freight(m, H, x, y0, y1, z0, z1, loads, rng, cab=True, doors=()):
    """The freight gondola into m: the deck x either side of the middle from z0 to z1, its underside y0, hung from the
    envelope (over y1), and each load, (kind, from, to) along it. "tanks" are cylinders lashed end to end, as many as fit
    the stretch; "shed" is one plated hold shut to the envelope, with a door in each wall and a dark mouth ahead; "room" and
    "goods" are stretches left to the caller's own, the first without A-frames. Without cab, no control car hangs under the fore end.
    doors are (z0, z1) stretches of the deck left open for a hull door the caller hangs."""
    top = y0 + FREIGHT_DECK
    open_box(m, x, y0, top, z0, z1, list(doors), ())
    for a, b in doors:
        # The hole's walls through the deck's thickness, so a shut door shows no gap round it.
        for z, o in ((a, 1), (b, -1)):
            poly(m, [(-x, y0, z), (x, y0, z), (x, top, z), (-x, top, z)], PL, (0, 0, o))
    for s in (-1, 1):
        K.obox(m, (s * x, y0, (z0 + z1) / 2), (s, 0, 0), -(z1 - z0) / 2, (z1 - z0) / 2, 0.1, FREIGHT_DECK + 0.5, 0, 0.35, ST)
    for legs in freight_legs(H, x, y0, z0, z1, loads):
        for p, q in legs:
            beam(m, p, q, GI, 0.55)
        for d in (0, 1):
            (p, q), (r, t) = legs[d], legs[1 - d]
            beam(m, p + (q - p) * 0.12, r + (t - r) * 0.62, GI, 0.3)
    if cab:
        freight_car_shell(m, x, y0, z0)
    for kind, a, b in loads:
        if kind == "tanks":
            y, r, fore = tanks(a, b, x, top, y1)
            for za in fore:
                zb, cone = za + TANK[0], 0.75 * r
                tank(m, y, r, za, (GI, BAG, PL, DE)[int(rng.integers(4))])
                for z in (za + cone + 0.8, zb - cone - 0.8):
                    tube(m, 0.0, y, z - 0.35, z + 0.35, r + 0.12, r + 0.12, ST, 14, cap0=ST, cap1=ST)
                    box(m, -0.8 * r, 0.8 * r, top, top + 0.55 * r, z - 0.5, z + 0.5, ST, top=False)
        elif kind == "shed":
            w, roof = x - 0.5, shed_roof(H, x, a, b)
            box(m, -w, w, top, roof, a, b, PL, top=False)
            K.face_on(m, (0.0, top, a), (0, 0, -1), -0.8 * w, 0.8 * w, 0.2, 0.86 * (roof - top), DK, lift=0.03)
            for s in (-1, 1):
                for z in np.arange(a, b + 0.1, (b - a) / max(1, round((b - a) / 8.0))):
                    K.obox(m, (s * w, top, z), (s, 0, 0), -0.25, 0.25, 0, roof - top, 0, 0.3, ST)
                K.face_on(m, (s * w, top, (a + b) / 2), (s, 0, 0), -5.0, 5.0, 0.2, 0.8 * (roof - top), DK, lift=0.03)
                K.face_on(m, (s * w, top, (a + b) / 2), (s, 0, 0), -4.8, 4.8, 0.4, 0.8 * (roof - top) - 0.2, PL, lift=0.06)


def freight_hulls(H, x, y0, y1, z0, z1, loads):
    """The freight gondola's collision hulls: the deck, the control car and each load. A plane passes between the frames."""
    yb, yt, za, zb = freight_car(y0, z0)
    car = Mesh()
    freight_cab(car, 0.62 * x, yb, yt, za, zb)
    out = [K.col_box(-x, x, y0, y0 + FREIGHT_DECK, z0, z1), car]
    for kind, a, b in loads:
        out.append(tank_hull(a, b, x, y0 + FREIGHT_DECK, y1) if kind == "tanks" else K.col_box(-x + 0.5, x - 0.5, y0 + FREIGHT_DECK, shed_roof(H, x, a, b), a, b))
    return out


def tank_hull(a, b, x, top, y1):
    m, (y, r, fore) = Mesh(), tanks(a, b, x, top, y1)
    for za in fore:
        tank(m, y, r, za, 0, cap=0)
    return m


def shed_roof(H, x, a, b):
    """How high a shed x out from the middle reaches into the envelope."""
    return min(H.under(x, z) for z in (a, b)) + 0.5


# ---- the tiered gondola: a liner's decks, each shorter and narrower than the one over it

TIER = 3.6                      # a deck's height, floor to floor, near enough: a car takes as many as fit
TIER_IN = (0.045, 0.1)          # how far each deck draws in at an end (of the car's length) and a side (of its half-width)
TIER_NOSE = 3.2                 # a deck's rounded ends, a multiple of its height


def tiers(x, y0, y1, z0, z1):
    """Each deck's (half-width, bottom, top, fore end, aft end), the top one first."""
    n = max(1, round((y1 - y0) / TIER))
    h, dz = (y1 - y0) / n, TIER_IN[0] * (z1 - z0)
    return [(x * (1 - TIER_IN[1] * i), y1 - h * (i + 1), y1 - h * i, z0 + dz * i, z1 - dz * 1.4 * i) for i in range(n)]


def tier_plan(w, yb, yt, za, zb):
    """A deck's two rounded ends in plan, (x, z) from starboard round the nose, then from port round the tail."""
    e, angles = TIER_NOSE * (yt - yb), np.radians(np.arange(0.0, 181.0, 18.0))
    return ([(w * math.cos(t), za + e - e * math.sin(t)) for t in angles], [(-w * math.cos(t), zb - e + e * math.sin(t)) for t in angles])


def tier_hulls(x, y0, y1, z0, z1):
    """Each deck's hull: its plan from floor to roof."""
    out = []
    for tier in tiers(x, y0, y1, z0, z1):
        m, plan = Mesh(), sum(tier_plan(*tier), [])
        for y, up in ((tier[1], -1), (tier[2], 1)):
            poly(m, [(px, y, pz) for px, pz in plan], 0, (0, up, 0))
        for (px, pz), (qx, qz) in zip(plan, plan[1:] + plan[:1]):
            poly(m, [(px, tier[1], pz), (qx, tier[1], qz), (qx, tier[2], qz), (px, tier[2], pz)], 0, np.cross((qx - px, 0.0, qz - pz), UP))
        out.append(m)
    return out


def tiered(m, H, x, y0, y1, z0, z1, front=False):
    """The tiered gondola into m: each deck a plated body rounded at both ends, a row of windows all the way round it and
    a white sill standing proud round its floor. A canvas fairing closes the top deck to the envelope. On the front
    gondola the lowest deck's nose is glazed tall, down near its floor, so the bridge sees down."""
    decks = tiers(x, y0, y1, z0, z1)
    for i, (w, yb, yt, za, zb) in enumerate(decks):
        h, e = yt - yb, TIER_NOSE * (yt - yb)
        a, b = za + e, zb - e
        n = max(1, round((b - a) / 3.4))
        ahead, astern = tier_plan(w, yb, yt, za, zb)
        bridge = front and i == len(decks) - 1
        along = lambda s, p, q: [(s * w, p + (q - p) * j / n) for j in range(1, n)]
        plan = ahead + along(-1, a, b) + astern + along(1, b, a)
        for y, out in ((yb, -1), (yt, 1)):
            poly(m, [(px, y, pz) for px, pz in plan], PL, (0, out, 0))
        for (px, pz), (qx, qz) in zip(plan, plan[1:] + plan[:1]):
            p, q = V((px, yb, pz)), V((qx, yb, qz))
            out = np.cross(q - p, UP)
            out = out / np.linalg.norm(out)
            half = np.linalg.norm(q - p) / 2
            poly(m, [p, q, q + UP * h, p + UP * h], PL, out)
            if bridge and out[2] < -0.3:
                # The bridge's nose: tall panes from near the floor, a rail across them at the band's foot.
                glazing(m, lambda t, v, p=p, q=q: p + (q - p) * t + UP * v * h, out, 0.03, 0.97, MACON[0], 0.78, 1)
                continue
            window_rows(m, (p + q) / 2 + UP * 0.42 * h, out, -half + 0.2, half - 0.2, 0.0, 0.36 * h)
            beam(m, p + out * 0.2 + UP * 0.25, q + out * 0.2 + UP * 0.25, WH, 0.6)
            if i == 0:
                rise = [V((c[0], max(yt, H.under(c[0], c[2]) + 0.8), c[2])) for c in (p, q)]
                poly(m, [V((p[0], yt, p[2])), V((q[0], yt, q[2])), rise[1], rise[0]], CV, out)


def plates(m):
    """Mesh m's plated, canvas and glazed faces, its hull: a solid part's hull is its own skin without its trim."""
    out = Mesh()
    out.faces = [f for f in m.faces if f[2] in (PL, CV, GL, GW)]
    return out


def mast(m, H, z, up):
    """A swept mast on the spine (up 1) or the keel (-1) at z, into m: a canvas blade raked aft off a low deckhouse that
    takes the owner's paint, and a steel aerial from its tip."""
    y = -H.under(0.0, z) if up > 0 else H.under(0.0, z)
    tall = 0.42 * H.RY
    if up > 0:
        taper_box(m, 3.4, y - 1.5, y + 2.4, z, z - 15.0, (0.5, 0.35), PL)
        taper_box(m, 3.4, y - 1.5, y + 2.4, z, z + 12.0, (0.5, 0.35), PL)
    rows = [(t, z - 7.0 + 12.0 * t ** 0.6, z + 6.0 + 4.5 * t ** 1.6, 1.5 * (1 - 0.8 * t)) for t in (0.0, 0.15, 0.35, 0.6, 1.0)]
    ring = lambda t, a, b, w: [V((px, y - up * 0.8 + up * tall * t, pz)) for px, pz in ((0, a), (w, a + 0.35 * (b - a)), (0, b), (-w, a + 0.35 * (b - a)))]
    loops = [ring(*r) for r in rows]
    for lo, hi in zip(loops, loops[1:]):
        for i in range(4):
            j = (i + 1) % 4
            q = [lo[i], lo[j], hi[j], hi[i]]
            mid = sum(q) / 4
            poly(m, q, CV, V((mid[0], 0.0, 0.0 if i in (0, 1, 2, 3) and abs(mid[0]) > 1e-3 else 1.0)))
    poly(m, loops[-1], CV, (0, up, 0))
    tip = V((0.0, y + up * (tall - 1.0), (rows[-1][1] + rows[-1][2]) / 2))
    beam(m, tip, tip + V((0.0, up * 0.35 * tall, 0.0)), ST, 0.25)


def mast_hull(H, z, up):
    m = Mesh()
    mast(m, H, z, up)
    return plates(m)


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
    """A battery of guns on the flank side (+1 starboard) about z, its ports at height y. Returns per gun bow first
    (gun, door, gun hull, muzzle, door hinge, casemate): the gun and its hull drawn stowed, the door shut, and the gun's own
    stretch of the casemate, which goes with the gas bag it stands on."""
    zs = [z + GUN_PITCH * (i - (guns - 1) / 2) for i in range(guns)]
    z0, z1 = zs[0] - DOOR[0] - 2.3, zs[-1] + DOOR[0] + 2.3

    def flank(yy, zz):
        k = H.prof(zz)
        return H.RX * k * math.sqrt(max(0.0, 1.0 - (yy / (H.RY * k)) ** 2))

    reach = [flank(yy, zz) for yy in (y - 4.2, y + 4.2) for zz in (z0, z1)]
    face, back = max(reach) + 0.6, min(reach) - 1.5
    out = []
    for zg in zs:
        casemate = Mesh()
        za, zb = z0 if zg == zs[0] else zg - GUN_PITCH / 2, z1 if zg == zs[-1] else zg + GUN_PITCH / 2
        box(casemate, min(side * back, side * face), max(side * back, side * face), y - 4.2, y + 4.2, za, zb, PL, bottom=True)
        # The port is lined in light girder steel inside a steel frame, so a dark gun run out of it reads against it.
        K.face_on(casemate, (side * face, y, zg), (side, 0, 0), -PORT[0] - 0.2, PORT[0] + 0.2, -PORT[1] - 0.2, PORT[1] + 0.2, ST, lift=0.02)
        K.face_on(casemate, (side * face, y, zg), (side, 0, 0), -PORT[0], PORT[0], -PORT[1], PORT[1], GI, lift=0.03)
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
        # Its inside, which faces out once it swings open, is bare light plate under any livery.
        K.face_on(door, (x0, y, zg), (-side, 0, 0), -DOOR[0], DOOR[0], -DOOR[1], DOOR[1], PL, lift=0.02)
        out.append((K.moved(g, R, muzzle), door, K.col_box(-0.9, 0.9, -1.0, 0.6, -8.0, 0.0, R, muzzle), tuple(muzzle),
                    (side * (face + DOOR[2] / 2), y + DOOR[1], zg), casemate))
    return out


def battery_motion(name, side, gun, gun_hull, door, muzzle, hinge_at):
    """Hinges one gun of a battery (its hull with it) and its door and keys them into the battery's action name."""
    hinge(gun, muzzle)
    hinge(gun_hull, muzzle)
    hinge(door, hinge_at)
    swing, (g0, g1) = DEPLOY
    action(door, name, "rotation", [(0.0, (0.0, 0.0, 0.0)), (swing, (0.0, 0.0, side * DOOR_OPEN)), (g1, (0.0, 0.0, side * DOOR_OPEN))])
    action(gun, name, "location", [(0.0, (0.0, 0.0, 0.0)), (g0, (0.0, 0.0, 0.0)), (g1, (side * GUN_RUN, 0.0, 0.0))])


# ---- the strafe wires, after the Pandora's: a ring at a gas bag seam, square across the hull, five posts out from the
# envelope's top and sides and two rings of four cables between their tops, open across the bottom. The Pandora's
# offsets off its 38.8 m envelope scale with the envelope's radius at the seam.

WIRE_R = 38.8                  # the Pandora's envelope radius its offsets are measured off
WIRE_POSTS = (330.0, 30.0, 90.0, 150.0, 210.0)   # degrees round from starboard toward the spine; 210 to 330 is open
WIRE_REACH = (18.3, 6.5, 14.2)                   # a post's top, the inner and the outer cable, metres off the Pandora's
WIRE_SIZE = (0.5, 0.2, 0.12)   # a post's side, a cable's width along the hull and its thickness, scaled with the ring


def strap(m, p, q, along, w, t, k):
    """A flat bar from p to q, w wide toward along and t thick across it."""
    p, q = V(p), V(q)
    x = (q - p) / np.linalg.norm(q - p)
    z = V(along) - x * np.dot(V(along), x)
    z = z / np.linalg.norm(z)
    b = Mesh()
    box(b, 0, float(np.linalg.norm(q - p)), -t / 2, t / 2, -w / 2, w / 2, k, bottom=True)
    return K.put(m, b, np.column_stack((x, np.cross(z, x), z)), p)


def wire_ring(H, z):
    """One ring at the station z, in the plane across the hull there: its drawn mesh, its hull and its runs as (from, to)
    pairs, posts first."""
    s = (H.RX + H.RY) / 2 * H.prof(z) / WIRE_R
    at = lambda deg, off: H.hull(math.radians(deg), z, off=off * s)
    post, inner, outer = WIRE_REACH
    runs = [(at(a, -1.0 / s), at(a, post)) for a in WIRE_POSTS]
    runs += [(at(a, d), at(b, d)) for d in (inner, outer) for a, b in zip(WIRE_POSTS, WIRE_POSTS[1:])]
    axis = V((0.0, 0.0, 1.0))
    m, col = Mesh(), Mesh()
    side, w, t = (v * s for v in WIRE_SIZE)
    for i, (p, q) in enumerate(runs):
        rw, rt, k = (side, side, FS) if i < len(WIRE_POSTS) else (w, t, CA)
        strap(m, p, q, axis, rw, rt, k)
        # A run's hull is its drawn bar. A player's airframe is metres deep, so a wire moving between two contact sweeps
        # cannot pass through it; an AI plane's ray strikes only a face it enters, so a thicker hull would not catch it.
        L = float(np.linalg.norm(q - p))
        x = (q - p) / L
        y = np.cross(axis, x)
        K.put(col, K.col_box(0, L, -rt / 2, rt / 2, -rw / 2, rw / 2), np.column_stack((x, y / np.linalg.norm(y), axis)), p)
    return m, col, runs


def wire_clearance(runs, fouls, step=1.0):
    """The least distance from a ring's runs to each foul as (name, metres), nearest first; a foul is (name, distance from
    each of an array of points), negative inside."""
    pts = np.array([p + (q - p) * u for p, q in runs for u in np.linspace(0.0, 1.0, max(2, int(np.linalg.norm(q - p) / step) + 1))])
    return sorted(((name, float(np.min(d(pts)))) for name, d in fouls), key=lambda c: c[1])


def foul_box(name, lo, hi):
    """A foul over the box lo to hi: each point's distance from it."""
    lo, hi = V(lo), V(hi)

    def d(p):
        o = np.maximum(lo - p, p - hi)
        return np.where(np.any(o > 0, axis=-1), np.linalg.norm(np.maximum(o, 0.0), axis=-1), np.max(o, axis=-1))
    return name, d


def foul_mesh(name, mesh, grow=0.0):
    """A foul over a mesh's bounds, grown by grow."""
    pts = np.array([p for f in mesh.faces for p in f[0]])
    return foul_box(name, pts.min(axis=0) - grow, pts.max(axis=0) + grow)


def foul_cone(name, apex, axis, half):
    """A foul over the cone of half-angle half degrees about axis from apex, a gun's line of fire: a point's distance
    off its surface."""
    apex, axis, half = V(apex), V(axis) / np.linalg.norm(axis), math.radians(half)

    def d(p):
        v = p - apex
        r = np.linalg.norm(v, axis=-1)
        off = np.arccos(np.clip(np.sum(v * axis, axis=-1) / np.maximum(r, 1e-6), -1.0, 1.0)) - half
        return np.where(r > 1e-6, np.where(off < math.pi / 2, r * np.sin(off), r), 0.0)
    return name, d


def wires(H, fouls, clear=2.0, step=1.0):
    """A ring at each of the hull's gas bag seams, stood clear of every foul by clear metres: at the seam, or slid fore or
    aft, nearest first, to the first station that is clear, at most a quarter of the neighbouring bag's length, so two
    rings never meet; a seam with no clear station has none. Returns the node wires, its hulls col_wire0.. and a line per
    seam for the build's log."""
    m, cols, log = Mesh(), {}, []
    for before, seam, after in zip(H.sect, H.sect[1:], H.sect[2:]):
        reach = min(seam - before, after - seam) / 4.0
        tries = [seam] + [seam + s * k * step for k in range(1, int(reach / step) + 1) for s in (-1, 1)]
        first = None
        for z in tries:
            ring, col, runs = wire_ring(H, z)
            near = wire_clearance(runs, fouls)
            first = first or near
            if not near or near[0][1] >= clear:
                break
        else:
            log.append("seam z %.1f left out, nothing clear within %.1f m; at the seam nearest %s" % (
                seam, reach, ", ".join("%s %.1f m" % c for c in first[:3])))
            continue
        moved = "at the seam" if z == seam else "slid %+.1f m to z %.1f" % (z - seam, z)
        log.append("seam z %.1f strung %s, nearest %s" % (seam, moved, ", ".join("%s %.1f m" % c for c in near[:3])))
        K.put(m, ring)
        cols["col_wire%d" % len(cols)] = col
    return m, cols, log


# ---- the hangar bay: a plated well hung under a floor, its opening shut by two leaves hinged at its outer edges. The
# open action swings both leaves down; the close is the same action played backward. Planes leave from the origin mark
# under the opening, clear of the well's hull.

BAY = (8.0, 11.0, 3.0)    # the opening's half-width and half-length, and how deep the well hangs under its floor
BAY_RIM = 1.2             # the casing's wall outside the opening
BAY_OPEN = (2.5, 90.0)    # the leaves swing down this many degrees over this many seconds
BAY_DROP = 9.0            # the launch origin under the opening
BAY_UNDER = 0.5           # a bay's hull under the floor it stands behind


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
    return casing, A.charred(casing, rng, 0.8), (0.0, fy - BAY_DROP, z), K.col_box(-X, X, fy - BAY_UNDER, fy + depth, z - hz - BAY_RIM, z + hz + BAY_RIM)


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

def emit_material(name, colour):
    """A bake material that gives off colour."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (*colour, 1.0)
    nt.links.new(em.outputs["Emission"], next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL").inputs["Surface"])
    nt.nodes.remove(next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"))
    return mat


def bake_canvas(B, objs, canvas_faces, out_dir, everything, name, size=2048):
    """Bakes which atlas texels are canvas (canvas_faces: per object, per polygon) into <name>_canvas.jpg.bin, what paint()
    needs beside the model file."""
    atlas_mat = objs[0].data.materials[0]
    kind_mats = [emit_material("mask_other", (0.0, 0.0, 0.0)), emit_material("mask_canvas", (1.0, 1.0, 1.0))]
    img = bpy.data.images.new("mask_kind", size, size, alpha=True, float_buffer=True)
    img.colorspace_settings.name = "Non-Color"
    scene = bpy.context.scene
    keep = scene.cycles.samples
    scene.cycles.samples = 1
    for o in objs:
        o.data.materials.clear()
        for mat in kind_mats:
            o.data.materials.append(mat)
        flags = canvas_faces[o.name]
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
    px = B._pixels(img)
    bpy.data.images.remove(img)
    B._write_jpeg(os.path.join(out_dir, name + "_canvas.jpg.bin"), B._dilate(px[:, :, :3], px[:, :, 3] > 0.5, steps=6), 90)


def places(path, stem, size, wanted):
    """Where each texel of atlas stem lies on the hull, read off the model file at path for its nodes named by wanted: the
    place (x, y, z) in the gamez frame, the texel's side in metres (0 where no face covers it) and whether its node is a
    stand-in. Row 0 is the bottom, as B._write_jpeg takes it."""
    with open(path, "rb") as f:
        data = f.read()
    n = struct.unpack_from("<I", data, 12)[0]
    doc, blob = json.loads(data[20:20 + n]), data[28 + n:]

    def read(i):
        a = doc["accessors"][i]
        v = doc["bufferViews"][a["bufferView"]]
        kind = {5126: np.float32, 5123: np.uint16, 5125: np.uint32}[a["componentType"]]
        wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]]
        if v.get("byteStride", wide * kind().nbytes) != wide * kind().nbytes:
            raise SystemExit("%s: interleaved vertices" % path)
        return np.frombuffer(blob, kind, a["count"] * wide, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, wide)

    at, side, coarse = np.zeros((size, size, 3), np.float32), np.zeros((size, size), np.float32), np.zeros((size, size), bool)
    for node in doc["nodes"]:
        if "mesh" not in node or not wanted(node["name"]):
            continue
        if "rotation" in node or "scale" in node:
            raise SystemExit("%s: %s is turned or scaled, its place is not read" % (path, node["name"]))
        for prim in doc["meshes"][node["mesh"]]["primitives"]:
            if doc["materials"][prim["material"]]["name"] != stem:
                continue
            tri = read(prim["indices"]).reshape(-1, 3)
            points = read(prim["attributes"]["POSITION"])[tri].astype(float) + np.array(node.get("translation", (0.0, 0.0, 0.0)))
            uv = read(prim["attributes"]["TEXCOORD_0"])[tri].astype(float) * (size, -size) + (0.0, size)
            for p, q in zip(points, uv):
                e, f = q[1] - q[0], q[2] - q[0]
                area = e[0] * f[1] - e[1] * f[0]
                if abs(area) < 1e-9:
                    continue
                x0, y0 = np.maximum(np.floor(q.min(axis=0)).astype(int) - 1, 0)
                x1, y1 = np.minimum(np.ceil(q.max(axis=0)).astype(int) + 1, size)
                dx, dy = np.meshgrid(np.arange(x0, x1) + 0.5 - q[0][0], np.arange(y0, y1) + 0.5 - q[0][1])
                u, v = (dx * f[1] - dy * f[0]) / area, (e[0] * dy - e[1] * dx) / area
                # Half a texel over each edge, so two faces that share one leave no gap.
                reach = 0.5 * max(np.hypot(*e), np.hypot(*f), np.hypot(*(f - e))) / abs(area)
                inside = (u >= -reach) & (v >= -reach) & (u + v <= 1.0 + reach)
                box_ = (slice(y0, y1), slice(x0, x1))
                at[box_][inside] = (p[0] + u[..., None] * (p[1] - p[0]) + v[..., None] * (p[2] - p[0]))[inside]
                side[box_][inside] = math.sqrt(np.linalg.norm(np.cross(p[1] - p[0], p[2] - p[0])) / abs(area))
                coarse[box_][inside] = node["name"] in ("mid", "far")
    return at, side, coarse


# How a hull's canvas looks, the shape's canvas key, each after ships in period photographs. TUNE by eye.
# strips: the Hindenburg and the USS Akron. taped: the Graf Zeppelin. patched: the USS Los Angeles. ribbed: the R100.
# girders: how many run from bow to stern, a divisor of 72 so each lies on the envelope's own points. light: how far light
# from above tells a strip that faces up from one that faces down. dip: how far the cloth turns in between two girders, radians.
# strip, panel, width, streak: how far each strip, each panel between two main frames, each width of cloth and the brushed
# dope along the hull differ in tone. seam, ring: the tape's half width in metres over a girder and a main frame, and how far
# it darkens. broken: the share of tape runs left faint. rough: the share of girders under a ragged strip of fresh dope.
CANVAS = {
    "strips": dict(girders=36, light=0.8, dip=0.015, strip=0.03, panel=0.012, width=0.0, streak=0.02, seam=(0.10, 0.10), ring=(0.15, 0.10), broken=0.0, rough=0.0),
    "taped": dict(girders=24, light=0.4, dip=0.02, strip=0.03, panel=0.03, width=0.02, streak=0.085, seam=(0.20, 0.34), ring=(0.20, 0.34), broken=0.35, rough=0.0),
    "patched": dict(girders=24, light=0.4, dip=0.02, strip=0.035, panel=0.125, width=0.03, streak=0.045, seam=(0.12, 0.16), ring=(0.15, 0.14), broken=0.2, rough=0.3),
    "ribbed": dict(girders=18, light=0.45, dip=0.16, strip=0.02, panel=0.025, width=0.015, streak=0.045, seam=(0.12, 0.12), ring=(0.15, 0.07), broken=0.0, rough=0.0),
}
BAG_SEAM = (0.35, 0.25)      # the ring between two gas bags on a hull with seams: its half width and how far it darkens
CLOTH_WIDTH = 1.4            # a width of cloth along the hull, metres
FIN_BAY, FIN_SAG = (4.5, 9.0), 0.11   # a fin's bay outward and along the hull, and the slope its cloth sags at beside a rib


def overlap(d, half, texel):
    """The share of a texel that a line half wide on each side covers, d from its middle."""
    return np.clip((np.minimum(half, d + texel / 2) - np.maximum(-half, d - texel / 2)) / texel, 0.0, 1.0)


def canvas(H, at, side, coarse, fin):
    """The canvas at each texel as (brightness, height in metres), in the look CANVAS[H.canvas]. The cloth is stretched over
    girders from bow to stern, so each strip between two is flat, or dips, and takes the light as one face: a step in tone
    at each girder. Tape covers the girders and the main frames, which stand where frame() builds a ring girder. H.seams adds a ring
    between each two gas bags. The texels fin marks have ribs along the hull and posts across them."""
    look = CANVAS[H.canvas]
    x, y, z = at[:, :, 0], at[:, :, 1], at[:, :, 2]
    along = np.linspace(-H.L, H.L, 4001)
    k = np.interp(z, along, [H.prof(float(v)) for v in along]).astype(np.float32)
    safe = np.maximum(k, 1e-3)
    th = np.arctan2(y / H.RY, x / H.RX)
    metres = np.hypot(H.RX * np.sin(th), H.RY * np.cos(th)) * safe
    texel = np.maximum(side, 1e-3)
    fin = fin & (side > 0)
    # Only the envelope's own skin: a gas bag's dome lies inside it, and a stand-in is a coarser polygon round it.
    skin = (side > 0) & ~fin & (k > 0.03) & (np.hypot(x / H.RX, y / H.RY) / safe > np.where(coarse, 0.95, 0.985))
    rng = np.random.default_rng(7)
    dice, grain = rng.random((64, 64)).astype(np.float32), rng.random((256, 256)).astype(np.float32)

    def noise(u, v):
        i, j = np.floor(u).astype(int), np.floor(v).astype(int)
        f, g = (w * w * (3 - 2 * w) for w in (u - i, v - j))
        lo, hi = (grain[i % 256, n % 256] * (1 - f) + grain[(i + 1) % 256, n % 256] * f for n in (j, j + 1))
        return lo * (1 - g) + hi * g

    def tape(size, d, die):
        """What a run of tape leaves of the brightness d from its middle; a run whose die falls under broken is faint."""
        return 1.0 - size[1] * np.where(die < look["broken"], 0.3 + die, 1.0) * overlap(d, size[0], texel)

    step = 2 * math.pi / look["girders"]
    strip, girder = np.floor(th / step).astype(int), np.round(th / step).astype(int)
    middle = (strip + 0.5) * step
    u = (th - middle) / (step / 2)
    half = step / 2 * np.maximum(metres, 1e-3)
    off = (1.0 - np.abs(u)) * half
    # Where the girders draw together the tape fades, so the bow and the stern do not end in a solid dark cap.
    room = np.clip((half - 0.5) / 1.5, 0.0, 1.0)
    main = np.unique(np.concatenate([H.section_z(i)[0::H.section_rings(i) // 6] for i in range(len(H.sect) - 1)] + [[-H.L, H.L]]).round(3))
    bay = np.clip(np.searchsorted(main, z) - 1, 0, len(main) - 2)
    fore, aft = z - main[bay], main[bay + 1] - z
    post, frame = np.minimum(fore, aft), np.where(fore < aft, bay, bay + 1)

    shade = (1 + look["light"] * np.sin(middle - look["dip"] * u)) / (1 + look["light"] * np.sin(th))
    shade = shade * (1 - look["strip"] * dice[strip % 64, 5]) * (1 - look["panel"] * dice[strip % 64, bay % 64])
    # The brush follows the girders, so its strokes narrow with them toward the bow, and fade before they are finer than a texel.
    round_ = th * H.RX
    brush = look["streak"] * np.clip(k / 0.4, 0.0, 1.0)
    stroke = 0.6 * noise(z / 9.0, round_ / 0.45 + 37) + 0.4 * noise(z / 3.1 + 11, round_ / 0.22)
    shade = shade * (1 - brush * np.maximum(2 - 4 * stroke, 0.0)) * (1 - 0.6 * look["streak"] * noise(z / 14.0 + 3, round_ / 5.0))
    shade = shade * (1 - look["width"] * grain[np.floor(z / CLOTH_WIDTH).astype(int) % 256, strip % 256])
    shade = shade * (1 - room * (1 - tape(look["seam"], off, dice[girder % 64, bay % 64])))
    shade = shade * (1 - np.minimum(2 * room, 1.0) * (1 - tape(look["ring"], post, dice[frame % 64, (strip + 31) % 64])))
    if look["rough"]:
        edge = 0.45 + 1.44 * noise(z / 1.7, girder * 9.7) * noise(z / 0.6 + 5, girder * 3.1 + 0.5)
        fresh = dice[girder * 7 % 64, bay // 3 % 64] < look["rough"]
        shade = shade * (1 - 0.26 * fresh * room * np.clip((edge - off) / 0.25, 0.0, 1.0) * (0.7 + 0.3 * noise(z / 0.8, round_ / 0.3)))
    for seam in H.sect[1:-1] if H.seams else ():
        shade = shade * (1 - BAG_SEAM[1] * overlap(np.abs(z - seam), BAG_SEAM[0], texel))
    shade = np.minimum(shade / np.percentile(shade[skin], 99.7), 1.0)
    high = -(step / 2 + look["dip"]) * half / 2 * (1 - u * u) * (1 - 0.5 * np.clip(1 - post / 2.5, 0.0, 1.0) ** 4) * np.minimum(room + 0.3, 1.0)

    out = np.hypot(x, y)
    (p, q), (i, j) = FIN_BAY, (np.floor(v / m).astype(int) for v, m in ((out, FIN_BAY[0]), (z, FIN_BAY[1])))
    c, d = (np.abs(v - np.round(v / m) * m) for v, m in ((out, p), (z, q)))
    fins = (1 - look["panel"] * dice[i % 64, j % 64]) * (1 - look["streak"] * stroke)
    fins = fins * (1 - 0.6 * look["seam"][1] * overlap(c, 0.14, texel)) * (1 - 0.6 * look["ring"][1] * overlap(d, 0.14, texel))
    fins_high = -FIN_SAG * p / 4 * (1 - (1 - 2 * c / p) ** 2)
    return np.where(fin, fins, np.where(skin, shade, 1.0)), np.where(fin, fins_high, np.where(skin, high, 0.0))


def relief(high, at, side):
    """The normal map of heights over the atlas, at half its size, in the frame and strength model_bake.bake writes. A step
    from one island of the atlas to the next, whose places lie apart, stays flat."""
    import model_bake as B
    n = np.zeros(high.shape + (3,), np.float32)
    n[:, :, 2] = 1.0
    for axis, sign in ((1, -1.0), (0, 1.0)):
        ahead, back = np.roll(at, -1, axis), np.roll(at, 1, axis)
        whole = (side > 0) & (np.roll(side, -1, axis) > 0) & (np.roll(side, 1, axis) > 0) & (np.linalg.norm(ahead - back, axis=2) < 4 * side)
        slope = (np.roll(high, -1, axis) - np.roll(high, 1, axis)) / (2 * np.maximum(side, 1e-3))
        n[:, :, 1 - axis] = np.where(whole, sign * slope, 0.0) / B.NORMAL_STRENGTH
    h = len(high) // 2
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    n = n.reshape(h, 2, h, 2, 3).mean(axis=(1, 3))
    return n / np.linalg.norm(n, axis=2, keepdims=True)


# The wear map's pattern, TUNE by eye, in metres unless named: how far soot trails off an engine, and a canvas panel's
# length and width round the hull in degrees.
SOOT_TRAIL, PANEL = 55.0, (14.0, 20.0)
PATCHED = 0.1       # the share of panels a run-down hull shows patched


def wear(H, at, engines):
    """How a hull wears at each texel's place (zeppelin-classes.md, "Wear"): red the dirt, soot behind engines and rain
    streaks; green how soon the paint goes, a flake or a patched panel; blue how far the sun bleaches it."""
    x, y, z = (at[:, :, i] for i in range(3))
    dice = np.random.default_rng(5).random((64, 64, 64)).astype(np.float32)

    def noise(*p):
        i = [np.floor(v).astype(int) for v in p]
        f = [v - k for v, k in zip(p, i)]
        f = [(v * v * (3 - 2 * v)).astype(np.float32) for v in f]
        out = 0.0
        for c in itertools.product((0, 1), repeat=3):
            w = 1.0
            for d, v in zip(c, f):
                w = w * (v if d else 1 - v)
            out = out + w * dice[tuple((k + d) % 64 for k, d in zip(i, c))]
        return out

    def rough(m):
        return 0.5 * noise(x / m, y / m, z / m) + 0.3 * noise(x / m * 2.1, y / m * 2.1, z / m * 2.1) + 0.2 * noise(x / m * 4.3, y / m * 4.3, z / m * 4.3)

    def step(a, b, v):
        t = np.clip((v - a) / (b - a), 0.0, 1.0)
        return t * t * (3 - 2 * t)

    up, zero = np.clip(y / H.RY, -1.0, 1.0), np.zeros_like(x)
    big, mid, fine = rough(45.0), rough(14.0), rough(4.0)
    rain = 0.6 * noise(zero + 3.0, y / 38.0 + 7.0, z / 1.6) + 0.4 * noise(zero + 9.0, y / 22.0 + 1.0, z / 0.8)
    soot = zero
    for p in engines:
        aft = np.maximum(z - p[2], 0.0)
        off = np.maximum(0.0, np.hypot(x - 0.8 * p[0], y - p[1] - 0.04 * aft) - 5.0) / (2.2 + 0.07 * aft)
        soot = np.maximum(soot, np.exp(-off * off) * np.clip((z - p[2] + 2.0) / 6.0, 0.0, 1.0) * np.exp(-aft / SOOT_TRAIL))
    clean = (1 - 0.42 * step(0.45, 0.8, rain) * step(0.75, -0.35, up) * (0.4 + big)) * (1 - 0.25 * step(0.45, 0.8, mid))
    clean = clean * (1 - 0.2 * step(0.3, -0.8, up) * (0.4 + big)) * (1 - np.clip(0.75 * soot * (0.5 + fine), 0.0, 0.9))
    around = np.degrees(np.arctan2(y, x))
    panel = tuple(np.floor(v / m).astype(int) % 64 for v, m in ((z, PANEL[0]), (around, PANEL[1])))
    inset = np.minimum(*(np.minimum((v / m) % 1.0, 1 - (v / m) % 1.0) * m for v, m in ((z, PANEL[0]), (around, PANEL[1]))))
    patch = np.clip(1 - dice[panel[0], panel[1], 11] / PATCHED, 0.0, 1.0) * step(0.0, 0.35, inset)
    flake = np.clip(2 * (0.45 * mid + 0.35 * fine + 0.12 * step(-0.75 * H.L, -H.L, z)) - 0.96, 0.0, 1.0)
    return np.stack([1 - clean, np.maximum(patch, flake), step(-0.1, 0.9, up) * (0.17 + 0.34 * big)], axis=2).astype(np.float32)


def paint(H, name, out_dir, layouts, is_fin, engines, is_car=None, size=2048, line_size=4096, near_size=1024):
    """Draws the hull's paint files off its model file and canvas maps, with no bake: the canvas's lines and framework (canvas)
    into <name>_lines.jpg.bin and their relief into <name>_n.jpg.bin, and for the skin's atlas <name> and the fixed parts'
    <name>_near each one's _wear.jpg.bin (wear, sooted behind engines, their middles) and _mask_<layout>.jpg.bin for each of
    layouts. A layout is fn(z, a, th, fin), the owner colour 1 to 3 (0 bare) of each canvas texel at z along the hull, a
    degrees above the waist, th round the hull; fin marks the texels is_fin(x, y, z) finds on a fin, by whatever value it
    gives them. With is_car, a layout is fn(z, a, th, fin, car) and car marks the texels is_car(x, y, z) finds on a gallery."""
    import model_bake as B
    path = os.path.join(out_dir, name + ".glb.bin")
    at, side, coarse = places(path, name, line_size, lambda n: n.startswith(("envelope", "fins")) or n in ("mid", "far"))
    shade, high = canvas(H, at, side, coarse, is_fin(at[:, :, 0], at[:, :, 1], at[:, :, 2]) > 0)
    bright = float(shade[side > 0].mean())
    if not 0.8 < bright < 0.98:
        raise SystemExit("%s: the canvas is %.3f bright on average, 0.8 to 0.98 expected" % (name, bright))
    B._write_jpeg(os.path.join(out_dir, name + "_lines.jpg.bin"), B._dilate(np.repeat(shade[:, :, None], 3, axis=2), side > 0, steps=6), 85)
    B._write_jpeg(os.path.join(out_dir, name + "_n.jpg.bin"), relief(high, at, side) * 0.5 + 0.5, 88)

    for stem, wear_size, mask_size in ((name, line_size, size), (name + "_near", near_size, near_size)):
        at, side, _ = places(path, stem, wear_size, lambda n: True)
        B._write_jpeg(os.path.join(out_dir, stem + "_wear.jpg.bin"), B._dilate(wear(H, at, engines), side > 0, steps=6), 85)
        at, side, _ = places(path, stem, mask_size, lambda n: True)
        covered = side > 0
        img = bpy.data.images.load(os.path.join(out_dir, stem + "_canvas.jpg.bin"))
        img.colorspace_settings.name = "Non-Color"
        if tuple(img.size) != (mask_size, mask_size):
            raise SystemExit("%s_canvas.jpg.bin is %d by %d, %d expected" % (stem, img.size[0], img.size[1], mask_size))
        painted = covered & (B._pixels(img)[:, :, 0] > 0.5)
        bpy.data.images.remove(img)
        x, y, z = (at[:, :, i].astype(float) for i in range(3))
        fin = np.where(painted, is_fin(x, y, z), False)
        a = np.degrees(np.arctan2(y, np.abs(x)))
        th = np.arctan2(y, x)
        car = None if is_car is None else painted & is_car(x, y, z)
        for layout, fn in layouts.items():
            slot = np.where(painted, fn(z, a, th, fin) if car is None else fn(z, a, th, fin, car), 0)
            rgb = np.stack([(slot == k).astype(np.float32) for k in (1, 2, 3)], axis=2)
            B._write_jpeg(os.path.join(out_dir, "%s_mask_%s.jpg.bin" % (stem, layout)), B._dilate(rgb, covered, steps=6), 90)


def bake_hull(B, name, skin, stand, near, frames, canvas_faces, args, everything):
    """Bakes a hull's three atlases: its skin <name> (skin, groups seen together, and the stand-ins), its fixed parts
    <name>_near, and its frames <name>_frame, whose thousands of small pieces would crowd the skin off one sheet."""
    solid = [o for group in skin for o in group]
    B.bake(name, skin + [[o] for o in stand], args.hull_size, args.out, everything, look_clean, shrink=stand, seen=near)
    bake_canvas(B, solid + stand, canvas_faces, args.out, everything, name)
    # A gallery's painted panes, 1.5 m by 0.75 m, take twice the texels a side to stay panes up close.
    painted = any(o.data.materials[p.material_index].name.startswith("hull_gallery") for o in near for p in o.data.polygons)
    B.bake(name + "_near", [near], 4096 if painted else 2048, args.out, everything, look_clean, seen=skin[0])
    bake_canvas(B, near, canvas_faces, args.out, everything, name + "_near", size=1024)
    B.bake(name + "_frame", [frames], 2048, args.out, everything, look, gap=2.0)


SWATCH = 2.0


def trimmed(meshes, wrecks):
    """Takes all but the plates out of the named wrecks and returns it by name. Its ribs, torn edges and engine are too small
    and too many for texels of their own, so each material gets one swatch, meshes["swatches"], for lay_trim() to lay them on."""
    trim = {}
    for name in wrecks:
        plates, trim[name] = Mesh(), Mesh()
        for f in meshes[name].faces:
            if f[2] in (FP, FS):
                plates.faces.append(f)
            elif np.linalg.norm(np.cross(f[0][1] - f[0][0], f[0][2] - f[0][0])) > 1e-9:
                trim[name].faces.append(f)
        meshes[name] = plates
    sheet = meshes["swatches"] = Mesh()
    for i, k in enumerate(sorted({k for m in trim.values() for _, _, k in m.faces})):
        x = -200.0 + 5.0 * i
        poly(sheet, [V(p) for p in ((x, 40, 0), (x + SWATCH, 40, 0), (x + SWATCH, 40, SWATCH), (x, 40, SWATCH))], k, V((0.0, 1.0, 0.0)))
    return trim


def lay_trim(B, obj, meshes, trim):
    """Gives each wreck of obj its trim back, on the baked swatches' texels, and takes the swatches away."""
    sheet, maps = obj.pop("swatches"), {}
    me = sheet.data
    for (_, _, k), p in zip(meshes["swatches"].faces, me.polygons):
        at = np.array([me.vertices[me.loops[l].vertex_index].co[:2] for l in p.loop_indices])
        maps[k] = np.linalg.lstsq(np.c_[at - at.min(axis=0), np.ones(len(at))], np.array([me.uv_layers[0].data[l].uv for l in p.loop_indices]), rcond=None)[0]
    for name, m in trim.items():
        pts, uvs = [], []
        for f, _, k in m.faces:
            a, n = f[1] - f[0], np.cross(f[1] - f[0], f[2] - f[0])
            b = np.cross(n, a)
            flat = np.array([(np.dot(p - f[0], a / np.linalg.norm(a)), np.dot(p - f[0], b / np.linalg.norm(b))) for p in f])
            flat -= flat.min(axis=0)
            flat = SWATCH * 0.05 + flat * min(1.0, SWATCH * 0.9 / flat.max())
            pts.append([(p[0], -p[2], p[1]) for p in f])
            uvs += [tuple(uv) for uv in np.c_[flat, np.ones(len(flat))] @ maps[k]]
        B._select([obj[name], textured(name + "_trim", pts, uvs, obj[name])])
        bpy.ops.object.join()
    bpy.data.objects.remove(sheet)


def textured(name, faces, uvs, like):
    """An object of faces, each its points in Blender's frame, on like's atlas and in its place."""
    count = itertools.accumulate((len(f) for f in faces), initial=0)
    new = bpy.data.meshes.new(name)
    new.from_pydata([p for f in faces for p in f], [], [list(range(i, i + len(f))) for i, f in zip(count, faces)])
    for d, uv in zip(new.uv_layers.new(name=like.data.uv_layers[0].name).data, uvs):
        d.uv = uv
    new.materials.append(like.data.materials[0])
    o = bpy.data.objects.new(name, new)
    o.matrix_world = like.matrix_world
    bpy.context.scene.collection.objects.link(o)
    return o


def soot(B, wrecks, sheet, path, everything, size):
    """Blackens each engine's wreck round its fire in the atlas at path. wrecks lists (object, nacelle's middle, its size, its
    design). The black thins with the distance from TEARS' fire, broken up by a noise, so the far end keeps its paint. The
    swatches (sheet) are what lies in the fire, black nearly all over."""
    name = "soot"
    mat = emit_material(name, (0.0, 0.0, 0.0))
    nt = mat.node_tree
    near, geo, noise = (nt.nodes.new("ShaderNode" + kind) for kind in ("Attribute", "NewGeometry", "TexNoise"))
    near.attribute_name = name
    noise.inputs["Scale"].default_value = 0.7
    noise.inputs["Detail"].default_value = 5.0
    nt.links.new(geo.outputs["Position"], noise.inputs["Vector"])
    # near + 1.2 * (noise - 0.5)
    add = nt.nodes.new("ShaderNodeMath")
    add.operation = "MULTIPLY_ADD"
    add.inputs[1].default_value = 1.2
    shift = nt.nodes.new("ShaderNodeMath")
    shift.operation = "SUBTRACT"
    shift.inputs[1].default_value = 0.6
    nt.links.new(noise.outputs["Fac"], add.inputs[0])
    nt.links.new(near.outputs["Fac"], add.inputs[2])
    nt.links.new(add.outputs["Value"], shift.inputs[0])
    nt.links.new(shift.outputs["Value"], next(n for n in nt.nodes if n.type == "EMISSION").inputs["Color"])
    kept = []
    for o, at, sz, design in [*wrecks, (sheet, None, "large", None)]:
        w, l, _ = ENGINE_SIZES[sz]
        reach = [0.85] * len(o.data.vertices) if design is None else []
        for v in o.data.vertices if design else ():
            p = V((v.co.x - at[0], v.co.z - at[1], -v.co.y - at[2])) / V((w, w, l)) - V((0.0, 2.0, TEARS[design][2]))
            reach.append(min(1.0, 1.35 - np.linalg.norm(p) / 9.0))
        o.data.attributes.new(name, "FLOAT", "POINT").data.foreach_set("value", reach)
        kept.append((o, o.data.materials[0]))
        o.data.materials.clear()
        o.data.materials.append(mat)
    img = bpy.data.images.new(name, size, size, alpha=True, float_buffer=True)
    img.colorspace_settings.name = "Non-Color"
    scene = bpy.context.scene
    keep, scene.cycles.samples = scene.cycles.samples, 1
    B._bake([[o for o, _ in kept]], everything, img, "EMIT")
    scene.cycles.samples = keep
    for o in everything:
        o.hide_render = False
    for o, was in kept:
        o.data.materials.clear()
        o.data.materials.append(was)
        o.data.attributes.remove(o.data.attributes[name])
    px = B._pixels(img)
    baked = near = px[:, :, 3] > 0.5
    for _ in range(3):
        near = near | np.roll(near, 1, 0) | np.roll(near, -1, 0) | np.roll(near, 1, 1) | np.roll(near, -1, 1)
    # The texels between two patches fill up half way, so no live part next to a wreck turns black.
    laid = 0.93 * near[:, :, None] * np.clip(B._dilate(px[:, :, :1].repeat(3, axis=2), baked, steps=3), 0.0, 1.0)
    atlas = bpy.data.images.load(path)
    rgb = B._pixels(atlas)[:, :, :3]
    B._write_jpeg(path, rgb * (1.0 - laid) + np.array((0.075, 0.07, 0.066)) * laid, 90)
    bpy.data.images.remove(atlas)
    bpy.data.images.remove(img)


def loosen(obj, name, source, faces):
    """obj[name], the numbered faces of source as an object of their own on the same texels, once both are baked: what
    breaks off. A torn plate (of a shell) is drawn from both sides."""
    me, plate = source.data, not source.name.endswith("prop")
    texels = me.uv_layers[0].data
    pts, uvs = [], []
    for i in faces:
        loops = list(me.polygons[i].loop_indices)
        for order in (loops, loops[::-1]) if plate else (loops,):
            pts.append([tuple(me.vertices[me.loops[l].vertex_index].co) for l in order])
            uvs += [tuple(texels[l].uv) for l in order]
    obj[name] = textured(name, pts, uvs, source)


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


def look_clean(albedo, ao, grime, relief):
    """look() without the soot, which the wear map lays on a hull as the game builds it."""
    return look(albedo, ao, 0.0 * grime, relief)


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
        elif asset == "GEN:gallery":
            glass = next(t for s, _, _, t, *_ in MATS if s == "hull_glass")
            out.append(B.Photo(stem, gallery_skin(*(by[k].colour.mean(axis=(0, 1)) for k in ("hull_plate", "hull_steel")), glass), None, tile))
        else:
            base = os.path.join(folder, asset)
            colour = B.repaint(B.load_photo(os.path.join(base, "diff_1k.jpg")), tint, paint, cover)
            if stem in CLEAN:
                # New canvas is one even colour: its dirt is the wear map's.
                out.append(B.Photo(stem, np.ones((8, 8, 3)) * colour.mean(axis=(0, 1)), None, tile))
                by[stem] = out[-1]
                continue
            if stem == "hull_bag":
                colour = colour + (colour.mean(axis=(0, 1)) - colour) * 0.7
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
    p.add_argument("--photos", help="the Poly Haven downloads (MATERIALS.md); default <data-root>/build-inputs/polyhaven, fetched by scripts/FetchPhotos.ps1")
    p.add_argument("--paint-only", action="store_true", help="draw the canvas lines and the paint masks again off the model file, with no bake")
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
    folder = args.photos or os.path.join(args.data_root, "build-inputs", "polyhaven")
    if not os.path.isdir(folder):
        raise SystemExit("no Poly Haven downloads at %s (scripts/FetchPhotos.ps1 fetches them)" % folder)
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
    "location" moves it off its rest in metres, "scale" scales it about the hinge. A tuple of paths keys each, the key's
    value a tuple of one (x, y, z) per path. Linear between keys. Objects that move together share the name."""
    import mathutils
    fps =bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
    rest = o.location.copy()
    data = o.animation_data_create()
    data.action = bpy.data.actions.get(name) or bpy.data.actions.new(name)
    edit = bpy.context.preferences.edit
    keep, edit.keyframe_new_interpolation_type = edit.keyframe_new_interpolation_type, "LINEAR"
    paths = path if isinstance(path, tuple) else (path,)
    for t, value in keys:
        for p, (x, y, z) in zip(paths, value if isinstance(path, tuple) else (value,)):
            if p == "rotation":
                o.rotation_euler = [math.radians(a) for a in (x, -z, y)]
                o.keyframe_insert("rotation_euler", frame=t * fps)
            elif p == "scale":
                o.scale = (x, z, y)
                o.keyframe_insert("scale", frame=t * fps)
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
    o.location, o.rotation_euler, o.scale = rest, (0.0, 0.0, 0.0), (1.0, 1.0, 1.0)


# ---- review renders

def review(obj, out):
    """A sunlit scene and a camera for review cells under out. Returns show(names), aim(target, direction,
    distance) in the gamez frame and shot(file stem)."""
    out = os.path.abspath(out)   # Blender takes a relative picture path from the drive's root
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
