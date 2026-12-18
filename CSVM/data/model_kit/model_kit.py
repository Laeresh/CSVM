"""The shared model generator: building blocks every generated model script stands on.

Lifted from generated_models/farm_town.py, whose output it must keep byte-identical: a face list on
city_blender.Mesh in the gamez frame (metres, Y up, the front facing +Z), each face carrying its
material as an index, planar faces mapped in metres over the material's tile (or face-normalised),
convex collision hulls, the wreck's parts, and the objects a model file holds (near0, far,
collision*, wreck_near0, wreck_far, debris*, wreck_collision*). docs/tooling.md, "Farm-town models",
has the node contract; generated_models/coal_town.py adds the photo-material atlas bake
(model_bake.py).

A generator calls configure() once with its material table's tile sizes and its char index before
building anything.
"""

import json
import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "city_models"))
import city_blender as cb  # noqa: E402

Mesh = cb.Mesh
UP = np.array((0.0, 1.0, 0.0))

# The calling generator's tile size per material index (None: face-normalised) and its char index.
TILE = []
CH = 0


def configure(tiles, char):
    global TILE, CH
    TILE, CH = list(tiles), char


def V(p):
    return np.asarray(p, dtype=float)


def poly(m, pts, k, out=None, size=None):
    """A planar face. A tiling material is mapped in metres over its tile, anchored in the world
    (u along the face's horizontal, v up it), so boards line up round a building; a face-normalised
    one spans 0..1 across the face, or across size when given."""
    pts = [V(p) for p in pts]
    n = sum(np.cross(pts[i], pts[(i + 1) % len(pts)]) for i in range(len(pts)))
    if out is not None and np.dot(n, out) < 0:
        n = -n
    n = n / np.linalg.norm(n)
    h = np.cross(UP, n)
    u = h / np.linalg.norm(h) if np.linalg.norm(h) > 1e-6 else np.array((1.0, 0.0, 0.0))
    w = np.cross(n, u)
    d = [(float(np.dot(p, u)), float(np.dot(p, w))) for p in pts]
    if TILE[k] is not None and size is None:
        uvs = [(a / TILE[k], b / TILE[k]) for a, b in d]
    else:
        a0, b0 = min(a for a, _ in d), min(b for _, b in d)
        su = size[0] if size else max(a for a, _ in d) - a0
        sv = size[1] if size else max(b for _, b in d) - b0
        uvs = [((a - a0) / su, (b - b0) / sv) for a, b in d]
    m.face(pts, uvs, k, n)


def patch(m, k, c, out, w, h, lift=0.03):
    """A face-normalised rectangle (a window, a door, a hole) w by h centred on c, lifted off the
    surface whose outward normal is out; its v runs up the surface."""
    out = V(out) / np.linalg.norm(out)
    u = np.cross(UP, out)
    u = u / np.linalg.norm(u) if np.linalg.norm(u) > 1e-6 else np.array((1.0, 0.0, 0.0))
    v = np.cross(out, u)
    c = V(c) + out * lift
    pts = [c - u * w / 2 - v * h / 2, c + u * w / 2 - v * h / 2, c + u * w / 2 + v * h / 2, c - u * w / 2 + v * h / 2]
    m.face(pts, [(0, 0), (1, 0), (1, 1), (0, 1)], k, out)


def box(m, x0, x1, y0, y1, z0, z1, k, top=True, bottom=False, sides=True):
    if sides:
        poly(m, [(x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)], k, (-1, 0, 0))
        poly(m, [(x1, y0, z0), (x1, y0, z1), (x1, y1, z1), (x1, y1, z0)], k, (1, 0, 0))
        poly(m, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], k, (0, 0, -1))
        poly(m, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], k, (0, 0, 1))
    if top:
        poly(m, [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], k, (0, 1, 0))
    if bottom:
        poly(m, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], k, (0, -1, 0))


def rot(rx=0.0, ry=0.0, rz=0.0):
    a, b, c = (math.radians(t) for t in (rx, ry, rz))
    X = np.array(((1, 0, 0), (0, math.cos(a), -math.sin(a)), (0, math.sin(a), math.cos(a))))
    Y = np.array(((math.cos(b), 0, math.sin(b)), (0, 1, 0), (-math.sin(b), 0, math.cos(b))))
    Z = np.array(((math.cos(c), -math.sin(c), 0), (math.sin(c), math.cos(c), 0), (0, 0, 1)))
    return Y @ X @ Z


def put(dst, src, R=None, t=(0, 0, 0), pivot=(0, 0, 0)):
    """src's faces into dst, turned by R about pivot, then moved by t."""
    R = np.eye(3) if R is None else R
    pv, t = V(pivot), V(t)
    for pts, uvs, k in src.faces:
        dst.faces.append(([R @ (p - pv) + pv + t for p in pts], uvs, k))
    return dst


def moved(src, R=None, t=(0, 0, 0), pivot=(0, 0, 0)):
    return put(Mesh(), src, R, t, pivot)


def prism(m, prof, z0, z1, wall, roof, end=None, ends=(True, True), bottom=False):
    """A cross-section prof [(x, y), ...] (convex) extruded from z0 to z1: vertical sides take
    wall, sloped or flat ones roof, the end polygons end (wall when None). The lowest flat side is
    left out unless bottom."""
    c = np.mean(prof, axis=0)
    low = min(p[1] for p in prof)
    for i in range(len(prof)):
        a, b = prof[i], prof[(i + 1) % len(prof)]
        if not bottom and abs(a[1] - low) < 1e-6 and abs(b[1] - low) < 1e-6:
            continue
        k = wall if abs(a[0] - b[0]) < 1e-6 else roof
        if k is None:
            continue
        mid = ((a[0] + b[0]) / 2 - c[0], (a[1] + b[1]) / 2 - c[1], 0)
        poly(m, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], k, mid)
    for z, on, s in ((z0, ends[0], -1), (z1, ends[1], 1)):
        if on:
            poly(m, [(x, y, z) for x, y in prof], wall if end is None else end, (0, 0, s))


def cylinder(m, cx, cz, r, y0, y1, n, wall, top=None, cone=0.0, phase=0.0, inner=None, tops=None, bottom=None):
    """An n-sided cylinder: a cone cap of rise cone (or a flat one) in top, inner faces in inner
    (an open stub, seen from above), per-corner wall heights tops (a torn top)."""
    ang = [math.radians(phase) + 2 * math.pi * i / n for i in range(n)]
    ring = [(cx + r * math.cos(a), cz + r * math.sin(a)) for a in ang]
    hs = tops or [y1] * n
    for i in range(n):
        j = (i + 1) % n
        (ax, az), (bx, bz) = ring[i], ring[j]
        pts = [(ax, y0, az), (bx, y0, bz), (bx, hs[j], bz), (ax, hs[i], az)]
        out = ((ax + bx) / 2 - cx, 0, (az + bz) / 2 - cz)
        poly(m, pts, wall, out)
        if inner is not None:
            s = 0.94
            ipts = [(cx + (p[0] - cx) * s, p[1], cz + (p[2] - cz) * s) for p in pts]
            poly(m, ipts, inner, (-out[0], 0, -out[2]))
    if top is not None:
        if cone > 0:
            apex = (cx, y1 + cone, cz)
            for i in range(n):
                j = (i + 1) % n
                (ax, az), (bx, bz) = ring[i], ring[j]
                poly(m, [(ax, y1, az), (bx, y1, bz), apex], top, ((ax + bx) / 2 - cx, r * 0.6, (az + bz) / 2 - cz))
        else:
            poly(m, [(x, y1, z) for x, z in ring], top, (0, 1, 0))
    if bottom is not None:
        poly(m, [(x, y0, z) for x, z in ring], bottom, (0, -1, 0))


def beam(m, p, q, k, t=0.1):
    """A square timber t thick from p to q."""
    p, q = V(p), V(q)
    d = q - p
    L = np.linalg.norm(d)
    x = d / L
    y = UP - x * np.dot(UP, x)
    y = y / np.linalg.norm(y) if np.linalg.norm(y) > 1e-6 else np.array((0.0, 0.0, 1.0))
    R = np.column_stack((x, y, np.cross(x, y)))
    b = Mesh()
    box(b, 0, L, -t / 2, t / 2, -t / 2, t / 2, k, bottom=True)
    return put(m, b, R, p)


# ---- collision hulls: closed convex solids

def col_box(x0, x1, y0, y1, z0, z1, R=None, t=(0, 0, 0), pivot=(0, 0, 0)):
    m = Mesh()
    box(m, x0, x1, y0, y1, z0, z1, 0, bottom=True)
    return moved(m, R, t, pivot)


def col_prism(prof, z0, z1):
    m = Mesh()
    prism(m, prof, z0, z1, 0, 0, bottom=True)
    return m


def col_cyl(cx, cz, r, y0, y1, n=8, cone=0.0):
    m = Mesh()
    cylinder(m, cx, cz, r, y0, y1, n, 0, top=0, cone=cone, bottom=0)
    return m


def col_frustum(b0, b1, y0, y1):
    m = Mesh()
    lo = [(-b0, -b0), (b0, -b0), (b0, b0), (-b0, b0)]
    hi = [(-b1, -b1), (b1, -b1), (b1, b1), (-b1, b1)]
    for i in range(4):
        j = (i + 1) % 4
        pts = [(lo[i][0], y0, lo[i][1]), (lo[j][0], y0, lo[j][1]), (hi[j][0], y1, hi[j][1]), (hi[i][0], y1, hi[i][1])]
        poly(m, pts, 0, ((lo[i][0] + lo[j][0]) / 2, 0, (lo[i][1] + lo[j][1]) / 2))
    poly(m, [(x, y1, z) for x, z in hi], 0, (0, 1, 0))
    poly(m, [(x, y0, z) for x, z in lo], 0, (0, -1, 0))
    return m


class Model:
    def __init__(self):
        self.near, self.far, self.cols = Mesh(), Mesh(), []
        self.wreck, self.wreck_far, self.debris, self.wreck_cols = Mesh(), Mesh(), [], []
        # Moving parts drawn in the model's frame, each its own file node (a rolling stock's truck0, axle0, rods0).
        self.parts = {}

    def turn(self, deg):
        for m in [self.near, self.far, self.wreck, self.wreck_far] + self.cols + self.debris + self.wreck_cols:
            cb.turn(m, deg)
        return self


# ---- wreck parts. Every piece takes an intact material or char (the rule in farm_town.py's docstring).

def scorch(m, rect, s=1.2, y=0.05):
    """The burnt ground plate: the footprint grown s times about its centre."""
    x0, x1, z0, z1 = rect
    cx, cz, hx, hz = (x0 + x1) / 2, (z0 + z1) / 2, (x1 - x0) / 2 * s, (z1 - z0) / 2 * s
    poly(m, [(cx - hx, y, cz - hz), (cx + hx, y, cz - hz), (cx + hx, y, cz + hz), (cx - hx, y, cz + hz)], CH, UP)


def sides(rect):
    """The footprint's four walls as (start, end, outward), round from the -Z side."""
    x0, x1, z0, z1 = rect
    return [((x0, 0, z0), (x1, 0, z0), (0, 0, -1)), ((x1, 0, z0), (x1, 0, z1), (1, 0, 0)),
            ((x1, 0, z1), (x0, 0, z1), (0, 0, 1)), ((x0, 0, z1), (x0, 0, z0), (-1, 0, 0))]


def wall_run(m, p, q, out, hs, wallk, rng, t=0.25, burnt=0.4):
    """A torn wall from p to q, its top at the heights hs (evenly spaced), the outer face the
    wall's paint or char, the inner face and the top char."""
    p, q, out = V(p), V(q), V(out)
    n = len(hs) - 1
    for i in range(n):
        a, b = p + (q - p) * i / n, p + (q - p) * (i + 1) / n
        ha, hb = hs[i], hs[i + 1]
        poly(m, [a, b, b + UP * hb, a + UP * ha], CH if rng.uniform() < burnt else wallk, out)
        ai, bi = a - out * t, b - out * t
        poly(m, [ai, bi, bi + UP * hb, ai + UP * ha], CH, -out)
        poly(m, [a + UP * ha, b + UP * hb, bi + UP * hb, ai + UP * ha], CH, UP)


def low_walls(m, rect, lo, hi, wallk, rng, skip=(), segs=4):
    for i, (p, q, out) in enumerate(sides(rect)):
        if i not in skip:
            wall_run(m, p, q, out, rng.uniform(lo, hi, segs + 1).tolist(), wallk, rng)


def rubble(m, cx, cz, r, h, rng):
    ring = [(cx + r * rng.uniform(0.7, 1.2) * math.cos(a), cz + r * rng.uniform(0.7, 1.2) * math.sin(a))
            for a in np.linspace(0, 2 * math.pi, 7)[:-1]]
    apex = (cx + rng.uniform(-0.3, 0.3) * r, h, cz + rng.uniform(-0.3, 0.3) * r)
    for i in range(6):
        (ax, az), (bx, bz) = ring[i], ring[(i + 1) % 6]
        poly(m, [(ax, 0.06, az), (bx, 0.06, bz), apex], CH, ((ax + bx) / 2 - cx, 0.5, (az + bz) / 2 - cz))


def slab(m, k, sx, sz, R, at, t=0.24):
    """A fallen roof or wall panel: its face in k, its underside char."""
    s = Mesh()
    box(s, -sx / 2, sx / 2, -t / 2, t / 2, -sz / 2, sz / 2, k, top=True, bottom=False)
    poly(s, [(-sx / 2, -t / 2, -sz / 2), (sx / 2, -t / 2, -sz / 2), (sx / 2, -t / 2, sz / 2), (-sx / 2, -t / 2, sz / 2)], CH, -UP)
    return put(m, s, R, at)


def plank(k, length, width, thick, R, at):
    m = Mesh()
    box(m, -length / 2, length / 2, -thick / 2, thick / 2, -width / 2, width / 2, k, bottom=True)
    return moved(m, R, at)


def scatter(rng, rect, mats, count, big=1.0):
    """Loose pieces round a footprint: planks and sheets lying on the ground, some propped at one end."""
    x0, x1, z0, z1 = rect
    cx, cz, reach = (x0 + x1) / 2, (z0 + z1) / 2, max(x1 - x0, z1 - z0) / 2
    out = []
    for i in range(count):
        a = 2 * math.pi * (i + rng.uniform(0.1, 0.9)) / count
        r = reach * rng.uniform(0.35, 1.0) + rng.uniform(0.3, 1.5) * big
        k = mats[int(rng.integers(len(mats)))]
        if rng.uniform() < 0.55:
            dims = (rng.uniform(2.0, 4.5) * big, 0.25 * big, 0.10 * big)
        else:
            dims = (rng.uniform(1.2, 2.2) * big, rng.uniform(0.8, 1.3) * big, 0.06 * big)
        tilt = rng.uniform(-14, 14)
        lift = abs(math.sin(math.radians(tilt))) * dims[0] / 2 + dims[2] / 2
        out.append(plank(k, *dims, rot(rng.uniform(-6, 6), rng.uniform(0, 360), tilt), (cx + r * math.cos(a), lift, cz + r * math.sin(a))))
    return out


def far_plate(md, rect, h):
    """The wreck's far box: the burnt plate and one low box."""
    x0, x1, z0, z1 = rect
    scorch(md.wreck_far, rect)
    box(md.wreck_far, x0 + 0.2, x1 - 0.2, 0, h, z0 + 0.2, z1 - 0.2, CH)


def gable_roof(m, hd, eave, ridge, z0, z1, k, over=0.4):
    """Two roof slabs overhanging the walls by over, each with its underside."""
    s = (ridge - eave) / hd
    for side in (-1, 1):
        lo = (side * (hd + over), eave - over * s)
        pts = [(lo[0], lo[1], z0 - over), (0, ridge, z0 - over), (0, ridge, z1 + over), (lo[0], lo[1], z1 + over)]
        poly(m, pts, k, (side * s, 1, 0))
        poly(m, [(p[0], p[1] - 0.12, p[2]) for p in pts], k, (-side * s, -1, 0))


def disc(m, k, c, r, n=12):
    """A face-normalised disc in the XY plane facing +Z (a wheel), centred on c."""
    cx, cy, cz = c
    pts = [V((cx + r * math.cos(2 * math.pi * i / n), cy + r * math.sin(2 * math.pi * i / n), cz)) for i in range(n)]
    uvs = [(0.5 + 0.5 * math.cos(2 * math.pi * i / n), 0.5 + 0.5 * math.sin(2 * math.pi * i / n)) for i in range(n)]
    m.face(pts, uvs, k, V((0, 0, 1)))


def write_panes(path, m, cells, lift=0.006):
    """Writes the lit windows a dusk or night draws over the model (GeneratedModels.WindowsOf) to path as
    {"windows": [[[x0, y0, z0, ... x3, y3, z3], ...], ...]}: a window per face of m whose material index
    cells names, a quad per cell (u0, v0, u1, v1) of the face's own UV span (u along it, v up it), lifted
    lift off the glass and wound outward like the face, in the gamez frame. Returns the window count."""
    out = []
    for pts, uvs, k in m.faces:
        if k not in cells:
            continue
        p0, a0 = V(pts[0]), V(uvs[0])
        basis = np.column_stack((V(uvs[1]) - a0, V(uvs[2]) - a0))
        n = np.cross(V(pts[1]) - p0, V(pts[2]) - p0)
        lifted = n / np.linalg.norm(n) * lift
        lo, hi = np.min(uvs, axis=0), np.max(uvs, axis=0)

        def at(u, v):
            s, t = np.linalg.solve(basis, lo + (hi - lo) * V((u, v)) - a0)
            return p0 + s * (V(pts[1]) - p0) + t * (V(pts[2]) - p0) + lifted

        quads = []
        for u0, v0, u1, v1 in cells[k]:
            quad = [at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)]
            if np.dot(np.cross(quad[1] - quad[0], quad[2] - quad[0]), n) < 0:
                quad = quad[::-1]
            quads.append([round(float(c), 4) for p in quad for c in p])
        out.append(quads)
    with open(path, "w") as f:
        json.dump({"windows": out}, f, separators=(",", ":"))
    return len(out)


def objects(md, mats, col_mat, wreck=True):
    objs = [cb.to_object("near0", md.near, 0, mats), cb.to_object("far", md.far, 0, mats)]
    objs += [cb.to_object("collision%d" % i, c, 0, col_mat) for i, c in enumerate(md.cols)]
    objs += [cb.to_object(name, m, 0, mats) for name, m in md.parts.items()]
    if wreck:
        objs += [cb.to_object("wreck_near0", md.wreck, 0, mats), cb.to_object("wreck_far", md.wreck_far, 0, mats)]
        objs += [cb.to_object("debris%d" % i, d, 0, mats) for i, d in enumerate(md.debris)]
        objs += [cb.to_object("wreck_collision%d" % i, c, 0, col_mat) for i, c in enumerate(md.wreck_cols)]
    return objs


# ---- detail blocks: framing, windows with depth, doors, stairs, railings, trestle bents, wheels. Each takes
# its material index; a wall frame is u along the wall (left to right seen from outside), v up, n out.

def frame_of(out):
    n = V(out) / np.linalg.norm(out)
    u = np.cross(UP, n)
    u = u / np.linalg.norm(u) if np.linalg.norm(u) > 1e-6 else np.array((1.0, 0.0, 0.0))
    return u, np.cross(n, u), n


def obox(m, c, out, u0, u1, v0, v1, n0, n1, k):
    """A box in the wall frame of out about the point c, closed on all six sides."""
    u, v, n = frame_of(out)
    b = Mesh()
    box(b, u0, u1, v0, v1, n0, n1, k, bottom=True)
    return put(m, b, np.column_stack((u, v, n)), c)


def face_on(m, c, out, u0, u1, v0, v1, k, lift=0.01):
    """A rectangle on a wall face in the wall frame about c, lifted off it, mapped in metres."""
    u, v, n = frame_of(out)
    c = V(c) + n * lift
    poly(m, [c + u * u0 + v * v0, c + u * u1 + v * v0, c + u * u1 + v * v1, c + u * u0 + v * v1], k, n)


def window(m, c, out, w, h, frame, glass, panes=(2, 2), t=0.08, proud=0.07):
    """A sash window: dark glass on the wall, a casing proud of it round the opening, a sill under it
    and muntins over the glass, so the frame throws a shadow. c is the opening's centre on the wall face."""
    hw, hh = w / 2, h / 2
    face_on(m, c, out, -hw, hw, -hh, hh, glass)
    obox(m, c, out, -hw - t, -hw, -hh, hh, 0, proud, frame)
    obox(m, c, out, hw, hw + t, -hh, hh, 0, proud, frame)
    obox(m, c, out, -hw - t, hw + t, hh, hh + t * 1.4, 0, proud + 0.02, frame)
    obox(m, c, out, -hw - t * 1.5, hw + t * 1.5, -hh - 0.07, -hh, 0, proud + 0.06, frame)
    cols, rows = panes
    for i in range(1, cols):
        x = -hw + w * i / cols
        obox(m, c, out, x - 0.025, x + 0.025, -hh, hh, 0.01, 0.04, frame)
    for j in range(1, rows):
        y = -hh + h * j / rows
        obox(m, c, out, -hw, hw, y - 0.03, y + 0.03, 0.01, 0.045, frame)


def door(m, c, out, w, h, leaf, frame, t=0.09, proud=0.07):
    """A door: its leaf just off the wall in a casing. c is the middle of its foot on the wall face."""
    hw = w / 2
    face_on(m, c, out, -hw, hw, 0, h, leaf, lift=0.02)
    obox(m, c, out, -hw - t, -hw, 0, h, 0, proud, frame)
    obox(m, c, out, hw, hw + t, 0, h, 0, proud, frame)
    obox(m, c, out, -hw - t, hw + t, h, h + t * 1.4, 0, proud + 0.02, frame)


def stairs(m, at, along, width, rise, steps, k, run=0.28):
    """Solid steps down from a landing edge whose middle is at (at its foot) to the ground, going along
    the horizontal direction along; rise is the landing's height over at."""
    a = V(along) / np.linalg.norm(along)
    R = np.column_stack((np.cross(UP, a), UP, a))
    s = Mesh()
    for i in range(steps):
        box(s, -width / 2, width / 2, 0, rise * (steps - i) / (steps + 1), i * run, (i + 1) * run, k)
    return put(m, s, R, at)


def railing(m, p, q, h, k, gap=0.32, t=0.07):
    """A railing from p to q on a deck: a top and a bottom rail and square balusters between."""
    p, q = V(p), V(q)
    beam(m, p + UP * h, q + UP * h, k, t * 1.4)
    beam(m, p + UP * 0.12, q + UP * 0.12, k, t)
    n = max(1, int(np.linalg.norm(q - p) / gap))
    for i in range(1, n):
        at = p + (q - p) * i / n
        beam(m, at + UP * 0.12, at + UP * h, k, t * 0.6)


def bent(m, a, b, y0, y1, k, t=0.3, ties=2, brace=True, posts=True):
    """A trestle bent between the points a and b (x, z): two posts from y0 to y1 (none when the
    panel shares another bent's), ties across at even heights and an X brace in each panel."""
    pa, pb = V((a[0], y0, a[1])), V((b[0], y0, b[1]))
    if posts:
        beam(m, pa, pa + UP * (y1 - y0), k, t)
        beam(m, pb, pb + UP * (y1 - y0), k, t)
    prev = y0
    for i in range(1, ties + 1):
        y = y0 + (y1 - y0) * i / ties
        beam(m, V((a[0], y, a[1])), V((b[0], y, b[1])), k, t * 0.8)
        if brace:
            beam(m, V((a[0], prev, a[1])), V((b[0], y, b[1])), k, t * 0.6)
            beam(m, V((b[0], prev, b[1])), V((a[0], y, a[1])), k, t * 0.6)
        prev = y


def wheel(m, c, r, w, k, n=12):
    """A closed drum turning about Z (a car's wheel, a boiler seen end on), centred on c, w wide."""
    d = Mesh()
    cylinder(d, 0, 0, r, -w / 2, w / 2, n, k, top=k, bottom=k)
    return put(m, d, rot(rx=90), c)


def spoked(m, c, r, k, n=16, spokes=6, t=0.12):
    """A spoked wheel in the XY plane about c (a sheave): a rim of n beams and the spokes to a hub."""
    c = V(c)
    ring = [c + V((r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), 0)) for i in range(n)]
    for i in range(n):
        beam(m, ring[i], ring[(i + 1) % n], k, t)
    for i in range(spokes):
        beam(m, c, ring[i * n // spokes], k, t * 0.6)
