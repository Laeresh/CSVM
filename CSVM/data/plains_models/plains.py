"""The Plains biome's generated models (PLAN-plains-biome C5): farmstead, fly-through barn, grain
town and pirate props, each with a wreck, and a derelict variant where the plan asks for one.

Run headless through scripts/MakeVegetationModel.ps1 -Folder plains_models -Species plains. Writes
models/<model>.glb.bin (and <model>_derelict.glb.bin) and one tiling texture per material,
models/<material stem>.png.bin (plains_textures.py), and with --render the montage cells.
analysis/plains-models/check_materials.py checks the wreck material rule below on the files.

A model file holds these mesh nodes, every one unmoved in the model's own frame (metres, Y up, the
footprint centred on the origin, the front facing +Z), the way CityModels reads its hulls:
- near0, far: the standing model and its distant box.
- collision0, collision1, ...: closed convex hulls (boxes, prisms, frusta), the standing model's
  collision. The fly-through barn's leave its passage open.
- wreck_near0, wreck_far: what stands after death, a shape per model type.
- debris0, debris1, ...: the wreck's loose pieces, each closed, lying where they come to rest; C6
  can throw them from the model's centre to there.
- wreck_collision0, ...: the wreck's low hulls.
A <model>_derelict.glb.bin holds only near0, far and collision*: its wreck is the intact file's.

Materials. Faces carry the surface class as a material index; every material is named after its
texture file, and a *.cutout material is double sided with alpha. The files embed no image.
The wreck rule for C6: wreck_near0, wreck_far and every debris piece use only the INTACT model's
own materials, plus `char`, the charred material, which is never swapped. A model with a derelict
variant has a twin of each of those materials, named with `_derelict` after the stem (red_boards ->
red_boards_derelict, lattice.cutout -> lattice_derelict.cutout), and its derelict near0 and far use
the twins (plus hole and opening, which no wreck uses). When the derelict variant dies, C6 shows the
intact file's wreck with every material that has a twin swapped to the twin, so a red barn leaves
red boards and a grey derelict barn grey ones.
"""

import argparse
import math
import os
import sys
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "city_models"))
sys.path.insert(0, HERE)
import city_blender as cb  # noqa: E402
import plains_textures as T  # noqa: E402

bpy = cb.bpy
vb = cb.vb
Mesh = cb.Mesh
UP = np.array((0.0, 1.0, 0.0))

RED, WHITE = (0.50, 0.15, 0.11), (0.83, 0.81, 0.75)
GREY = (0.47, 0.45, 0.41)

# (name, tile metres or None for face-normalised, painter)
MATS = [
    ("red_boards", 2.0, lambda: T.boards("red_boards", RED, k=8, vertical=True)),
    ("white_boards", 2.0, lambda: T.boards("white_boards", WHITE)),
    ("elevator_boards", 2.0, lambda: T.boards("elevator_boards", (0.52, 0.49, 0.44), k=8, vertical=True, weather=0.4, bands=1)),
    ("ochre_boards", 2.0, lambda: T.boards("ochre_boards", (0.71, 0.60, 0.40))),
    ("green_boards", 2.0, lambda: T.boards("green_boards", (0.60, 0.66, 0.55))),
    ("wood", 2.0, lambda: T.boards("wood", (0.50, 0.41, 0.30), k=8, vertical=True, weather=0.3)),
    ("char", 2.0, T.char),
    ("shingle", 2.0, lambda: T.shingle("shingle", (0.30, 0.27, 0.24))),
    ("tin", 2.4, lambda: T.tin("tin", (0.62, 0.63, 0.64))),
    ("galvanised", 2.0, lambda: T.corrugated("galvanised")),
    ("concrete", 4.8, T.concrete),
    ("canvas", 2.0, lambda: T.canvas("canvas", (0.56, 0.53, 0.41))),
    ("brick", 8.0, T.brick),
    ("steel", 2.0, T.steel),
    ("flap", None, lambda: T.flap((0.56, 0.53, 0.41))),
    ("crate", None, T.crate),
    ("window", None, T.window),
    ("shopwindow", None, T.shopwindow),
    ("door", None, lambda: T.door((0.28, 0.33, 0.27))),
    ("barn_door", None, lambda: T.barn_door(RED, WHITE)),
    ("opening", None, T.opening),
    ("sign", None, T.sign),
    ("hole.cutout", None, T.hole),
    ("lattice.cutout", None, lambda: T.lattice((0.46, 0.47, 0.49))),
    ("wheel.cutout", None, T.wheel),
    ("vane.cutout", None, T.vane),
    # The derelict twins: one per material a derelict-capable model's intact variant uses.
    ("red_boards_derelict", 2.0, lambda: T.boards("red_boards_derelict", GREY, k=8, vertical=True, weather=1.0)),
    ("white_boards_derelict", 2.0, lambda: T.boards("white_boards_derelict", GREY, weather=1.0)),
    ("wood_derelict", 2.0, lambda: T.boards("wood_derelict", (0.44, 0.41, 0.37), k=8, vertical=True, weather=1.0)),
    ("shingle_derelict", 2.0, lambda: T.shingle("shingle_derelict", (0.34, 0.33, 0.31))),
    # Weathered zinc, a dull grey well under the new sheet's.
    ("galvanised_derelict", 2.0, lambda: T.corrugated("galvanised_derelict", rust=1.0, tone=(0.36, 0.36, 0.35))),
    ("brick_derelict", 8.0, T.brick),
    ("steel_derelict", 2.0, lambda: T.steel(rust=0.8)),
    ("window_derelict", None, lambda: T.window(True)),
    ("door_derelict", None, lambda: T.door((0.40, 0.39, 0.36))),
    ("barn_door_derelict", None, lambda: T.barn_door(GREY, (0.66, 0.65, 0.62))),
    ("lattice_derelict.cutout", None, lambda: T.lattice((0.45, 0.31, 0.21))),
    ("wheel_derelict.cutout", None, lambda: T.wheel(True)),
    ("vane_derelict.cutout", None, lambda: T.vane(rust=0.8)),
    # The concrete elevator's: added last, so every earlier material keeps its index and every other model its bytes.
    ("silo_concrete", 4.8, T.silo),
    ("band_paint", 2.0, lambda: T.band_paint((0.50, 0.14, 0.11))),
    ("coop_sign", None, T.coop_sign),
    ("ladder.cutout", None, T.ladder),
    # The concrete elevator's other painted names, each on its own variant file (ELEVATOR_NAMES).
    ("coop_sign_2", None, lambda: T.coop_sign("PRAIRIE STAR CO-OP")),
    ("coop_sign_3", None, lambda: T.coop_sign("HIGH PLAINS GRAIN")),
    ("coop_sign_4", None, lambda: T.coop_sign("SIX MILE ELEVATOR")),
]
M = {name.split(".")[0]: i for i, (name, _, _) in enumerate(MATS)}
TILE = [t for _, t, _ in MATS]
CH = M["char"]


def mat(name, der=False):
    """A material by stem; der takes its derelict twin where it has one."""
    return M[name + "_derelict"] if der and name + "_derelict" in M else M[name]


# ---- geometry on city_blender.Mesh (faces in the gamez frame, the class a material index)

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

    def turn(self, deg):
        for m in [self.near, self.far, self.wreck, self.wreck_far] + self.cols + self.debris + self.wreck_cols:
            cb.turn(m, deg)
        return self


# ---- wreck parts. Every piece takes an intact material or char (the rule in the docstring).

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


def corner_wreck(md, rect, eave, wk, rk, rng, chimney):
    """A house burnt out: one corner of wall standing nearly to the eave, the chimney whole, the
    rest torn down to the sill, a roof panel fallen in on the rubble."""
    x0, x1, z0, z1 = rect
    W = md.wreck
    scorch(W, rect)
    a = min(3.6, (z1 - z0) * 0.5)
    b = min(3.0, (x1 - x0) * 0.5)
    tall = eave * 0.95
    wall_run(W, (x1, 0, z1 - a), (x1, 0, z1), (1, 0, 0), [0.6, 1.4 + rng.uniform(0, 0.8), 2.6 + rng.uniform(0, 0.8), tall], wk, rng, burnt=0.25)
    wall_run(W, (x1, 0, z1), (x1 - b, 0, z1), (0, 0, 1), [tall, 2.4 + rng.uniform(0, 0.8), 0.5], wk, rng, burnt=0.25)
    wall_run(W, (x1, 0, z0), (x1, 0, z1 - a), (1, 0, 0), rng.uniform(0.1, 0.8, 4).tolist(), wk, rng)
    wall_run(W, (x1 - b, 0, z1), (x0, 0, z1), (0, 0, 1), rng.uniform(0.1, 0.8, 4).tolist(), wk, rng)
    low_walls(W, rect, 0.1, 0.8, wk, rng, skip=(1, 2))
    cx, cz, top = chimney
    box(W, cx - 0.3, cx + 0.3, 0, top, cz - 0.3, cz + 0.3, M["brick"])
    rubble(W, (x0 + x1) / 2 - 0.5, (z0 + z1) / 2, min(x1 - x0, z1 - z0) * 0.3, 1.4, rng)
    slab(W, rk, (x1 - x0) * 0.6, (z1 - z0) * 0.45, rot(rng.uniform(-8, 8), rng.uniform(-20, 20), 22), ((x0 + x1) / 2 - 0.8, 1.1, (z0 + z1) / 2 + 0.5))
    md.debris += scatter(rng, rect, [wk, rk, CH], 6)
    far_plate(md, rect, 1.0)
    box(md.wreck_far, x1 - 0.3, x1, 0, tall, z1 - a, z1, wk)
    box(md.wreck_far, cx - 0.3, cx + 0.3, 0, top, cz - 0.3, cz + 0.3, M["brick"])
    md.wreck_cols += [col_box(x0, x1, 0, 1.2, z0, z1), col_box(x1 - 0.3, x1, 0, tall, z1 - a, z1),
                      col_box(x1 - b, x1, 0, tall, z1 - 0.3, z1), col_box(cx - 0.3, cx + 0.3, 0, top, cz - 0.3, cz + 0.3)]


def caved_barn(md, hw, L, eave, wk, rk, rng, big=1.0):
    """A barn burnt with its frame standing: side walls near the eave, the gable ends torn lower,
    the roof fallen in between them in a V down to the floor."""
    W = md.wreck
    rect = (-hw, hw, -L / 2, L / 2)
    scorch(W, rect)
    for i, (p, q, out) in enumerate(sides(rect)):
        lo, hi = (0.55, 1.0) if i % 2 else (0.3, 0.85)
        wall_run(W, p, q, out, (rng.uniform(lo, hi, 6) * eave).tolist(), wk, rng, burnt=0.3)
    rest = 0.5 * eave
    for s in (-1, 1):
        for z0, z1 in ((-L / 2 + 0.3, 0.0), (0.0, L / 2 - 0.3)):
            xi, yi = s * rng.uniform(0.3, 1.5) * big, rng.uniform(0.8, 2.0) * big
            pts = [(s * (hw - 0.3), rest, z0), (xi, yi, z0), (xi, yi, z1), (s * (hw - 0.3), rest, z1)]
            poly(W, pts, rk, (-s * (rest - yi), hw, 0))
            poly(W, [(p[0], p[1] - 0.15, p[2]) for p in pts], CH, (s * (rest - yi), -hw, 0))
    for z in (-L / 4, L / 4):
        rubble(W, 0, z, hw * 0.35, 1.2 * big, rng)
    md.debris += scatter(rng, rect, [wk, rk, CH], 8, big)
    far_plate(md, rect, 0.6 * eave)
    md.wreck_cols += [col_box(-hw, -hw + 0.3, 0, 0.75 * eave, -L / 2, L / 2), col_box(hw - 0.3, hw, 0, 0.75 * eave, -L / 2, L / 2),
                      col_box(-hw, hw, 0, rest, -L / 2, L / 2)]


# ---- the farmstead

def gable_roof(m, hd, eave, ridge, z0, z1, k, over=0.4):
    """Two roof slabs overhanging the walls by over, each with its underside."""
    s = (ridge - eave) / hd
    for side in (-1, 1):
        lo = (side * (hd + over), eave - over * s)
        pts = [(lo[0], lo[1], z0 - over), (0, ridge, z0 - over), (0, ridge, z1 + over), (lo[0], lo[1], z1 + over)]
        poly(m, pts, k, (side * s, 1, 0))
        poly(m, [(p[0], p[1] - 0.12, p[2]) for p in pts], k, (-side * s, -1, 0))


def house(der=False, seed="house", w=9.0, d=7.0, eave=5.0, ridge=7.8, wall="white_boards", porch=False):
    """A frame farmhouse, one and a half storeys, the ridge along its width and the door on the
    long front (+Z). Built across X and turned."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    hd, hl = d / 2, w / 2
    wk, rk, bk = mat(wall, der), mat("shingle", der), mat("brick", der)
    prof = [(-hd, 0), (hd, 0), (hd, eave), (0, ridge), (-hd, eave)]
    n = md.near
    prism(n, prof, -hl, hl, wk, None)
    gable_roof(n, hd, eave, ridge, -hl, hl, rk)
    box(n, -0.3, 0.3, ridge - 1.2, ridge + 0.9, hl * 0.35 - 0.3, hl * 0.35 + 0.3, bk)
    win = mat("window", der)
    patch(n, M["hole"] if der else M["door"], (hd, 1.1, -hl * 0.35), (1, 0, 0), 1.0, 2.2)
    for z in (hl * 0.15, hl * 0.62):
        patch(n, win, (hd, 1.8, z), (1, 0, 0), 0.9, 1.4)
    for z in (-hl * 0.5, hl * 0.4):
        patch(n, win, (-hd, 1.8, z), (-1, 0, 0), 0.9, 1.4)
    for s in (-1, 1):
        patch(n, win, (hd * 0.4 * s, 1.8, s * hl), (0, 0, s), 0.9, 1.4)
        patch(n, win, (0, eave + 0.9, s * hl), (0, 0, s), 0.7, 1.0)
    if porch:
        box(n, hd, hd + 2.0, 2.9, 3.05, -hl * 0.7, hl * 0.7, rk, bottom=True)
        for z in (-hl * 0.66, 0, hl * 0.66):
            box(n, hd + 1.75, hd + 1.9, 0, 2.9, z - 0.08, z + 0.08, wk, top=False)
    if der:
        roof_n = V(((ridge - eave) / hd, 1, 0))
        for f in (0.35, 0.7):
            patch(n, M["hole"], ((1 - f) * hd, eave + (ridge - eave) * f, rng.uniform(-0.6, 0.6) * hl), roof_n, 2.4, 1.8, lift=0.06)
        patch(n, M["hole"], (-hd, 3.4, hl * 0.05), (-1, 0, 0), 1.2, 1.0)
    prism(md.far, prof, -hl, hl, wk, rk)
    md.cols.append(col_prism(prof, -hl, hl))
    corner_wreck(md, (-hd, hd, -hl, hl), eave, M[wall], M["shingle"], rng, (0, hl * 0.35, ridge + 0.9))
    return md.turn(-90)


def gambrel(hw, eave, bx, by, ridge):
    return [(-hw, 0), (hw, 0), (hw, eave), (bx, by), (0, ridge), (-bx, by), (-hw, eave)]


def hay_hood(m, z, ridge, wk, rk, size=1.2):
    prism(m, [(-size, ridge - 1.4 * size), (size, ridge - 1.4 * size), (0, ridge - 0.2 * size)], z, z + 1.2 * size,
          wk, rk, ends=(False, True), bottom=True)


def _roof_at(prof, x):
    """The height and outward normal of the profile's roof (a sloped side) over x."""
    c = np.mean(prof, axis=0)
    for i in range(len(prof)):
        a, b = V(prof[i]), V(prof[(i + 1) % len(prof)])
        if abs(a[0] - b[0]) < 1e-6 or min(a[1], b[1]) <= 0 or not min(a[0], b[0]) <= x <= max(a[0], b[0]):
            continue
        e = b - a
        nn = V((e[1], -e[0]))
        if np.dot(nn, (a + b) / 2 - c) < 0:
            nn = -nn
        return a[1] + e[1] * (x - a[0]) / e[0], (nn[0], nn[1], 0)
    raise ValueError("no roof over x = %.2f" % x)


def barn(der=False, seed="barn"):
    """A gambrel barn, 12 m by 22 m and 10.6 m to the ridge, a sliding door and a hay hood over the
    loft door on each gable (the brief's description; no picture)."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    hw, L, eave, bx, by, ridge = 6.0, 22.0, 5.0, 4.3, 8.4, 10.6
    wk, rk = mat("red_boards", der), mat("shingle", der)
    prof = gambrel(hw, eave, bx, by, ridge)
    n = md.near
    prism(n, prof, -L / 2, L / 2, wk, rk)
    for s in (-1, 1):
        patch(n, mat("barn_door", der), (0, 2.1, s * L / 2), (0, 0, s), 4.0, 4.2)
        patch(n, M["opening"] if der else M["barn_door"], (0, 7.0, s * L / 2), (0, 0, s), 2.0, 1.8)
        for z in (-5.0, 5.0):
            patch(n, mat("window", der), (s * hw, 3.2, z), (s, 0, 0), 0.8, 0.8)
        h = Mesh()
        hay_hood(h, L / 2, ridge, wk, rk)
        put(n, h, rot(ry=0 if s > 0 else 180))
    if der:
        for x, z in ((hw - 0.8, -3.0), (2.0, 4.0), (-2.5, -6.5)):
            y, out = _roof_at(prof, x)
            patch(n, M["hole"], (x, y, z), out, 3.0, 2.2, lift=0.08)
        patch(n, M["hole"], (-hw, 2.6, 7.5), (-1, 0, 0), 1.4, 1.6)
    prism(md.far, prof, -L / 2, L / 2, wk, rk)
    md.cols.append(col_prism(prof, -L / 2, L / 2))
    caved_barn(md, hw, L, eave, M["red_boards"], M["shingle"], rng)
    return md


# The passage of the fly-through barn: clear width and height (the C5 report has the sizing).
PASSAGE_W, PASSAGE_H = 34.0, 15.0


def big_barn(seed="big_barn"):
    """The large barn open at both ends: a gambrel 40 m wide, 44 m long, 30 m to the ridge, with a
    passage PASSAGE_W wide and PASSAGE_H high straight through, lined inside, its hulls round it."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    hw, L, eave, bx, by, ridge = 20.0, 44.0, 17.0, 14.0, 25.0, 30.0
    pw, ph = PASSAGE_W / 2, PASSAGE_H
    wk, rk, ik = M["red_boards"], M["shingle"], M["wood"]
    prof = gambrel(hw, eave, bx, by, ridge)
    top = [(-hw, eave), (hw, eave), (bx, by), (0, ridge), (-bx, by)]
    for m in (md.near, md.far):
        prism(m, prof, -L / 2, L / 2, wk, rk, ends=(False, False))
        for s in (-1, 1):
            z = s * L / 2
            poly(m, [(-hw, 0, z), (-pw, 0, z), (-pw, eave, z), (-hw, eave, z)], wk, (0, 0, s))
            poly(m, [(pw, 0, z), (hw, 0, z), (hw, eave, z), (pw, eave, z)], wk, (0, 0, s))
            poly(m, [(-pw, ph, z), (pw, ph, z), (pw, eave, z), (-pw, eave, z)], wk, (0, 0, s))
            poly(m, [(x, y, z) for x, y in top], wk, (0, 0, s))
            # The passage lining, seen through the open ends.
            poly(m, [(s * pw, 0, -L / 2), (s * pw, 0, L / 2), (s * pw, ph, L / 2), (s * pw, ph, -L / 2)], ik, (-s, 0, 0))
        poly(m, [(-pw, ph, -L / 2), (pw, ph, -L / 2), (pw, ph, L / 2), (-pw, ph, L / 2)], ik, (0, -1, 0))
    n = md.near
    for s in (-1, 1):
        patch(n, M["barn_door"], (0, by - 1.0, s * L / 2), (0, 0, s), 3.0, 2.6)
        for zz in (-15.0, -5.0, 5.0, 15.0):
            patch(n, M["window"], (s * hw, 11.0, zz), (s, 0, 0), 1.2, 1.2)
        h = Mesh()
        hay_hood(h, L / 2, ridge, wk, rk, size=2.2)
        put(n, h, rot(ry=0 if s > 0 else 180))
    # Hulls: the two side walls and the roof block over the passage, none inside it.
    md.cols += [col_box(-hw, -pw, 0, eave, -L / 2, L / 2), col_box(pw, hw, 0, eave, -L / 2, L / 2),
                col_prism([(-hw, ph), (hw, ph), (hw, eave), (bx, by), (0, ridge), (-bx, by), (-hw, eave)], -L / 2, L / 2)]
    caved_barn(md, hw, L, eave, wk, rk, rng, big=1.8)
    return md


def tower(b0, b1, H, bays, k, whole=False):
    """A tapered four-legged lattice tower of face-normalised bays, one quad per bay and face, or
    one quad per face tiled bays times up it (the far box)."""
    m = Mesh()
    steps = [(0, bays)] if whole else [(i, i + 1) for i in range(bays)]
    for f in range(4):
        face = Mesh()
        for i, j in steps:
            y0, y1 = H * i / bays, H * j / bays
            h0, h1 = b0 + (b1 - b0) * i / bays, b0 + (b1 - b0) * j / bays
            face.face([V((-h0, y0, h0)), V((h0, y0, h0)), V((h1, y1, h1)), V((-h1, y1, h1))],
                      [(0, 0), (1, 0), (1, j - i), (0, j - i)], k, V((0, 0.1, 1)))
        put(m, face, rot(ry=90 * f))
    return m


def disc(m, k, c, r, n=12):
    """A face-normalised disc in the XY plane facing +Z (a wheel), centred on c."""
    cx, cy, cz = c
    pts = [V((cx + r * math.cos(2 * math.pi * i / n), cy + r * math.sin(2 * math.pi * i / n), cz)) for i in range(n)]
    uvs = [(0.5 + 0.5 * math.cos(2 * math.pi * i / n), 0.5 + 0.5 * math.sin(2 * math.pi * i / n)) for i in range(n)]
    m.face(pts, uvs, k, V((0, 0, 1)))


def windmill(der=False, seed="windmill"):
    """A steel lattice windmill, 12 m to the platform, a 3 m multi-blade wheel and a tail vane."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    H, b0, b1 = 12.0, 1.6, 0.45
    lk, wh, st, wd, vn = (mat(x, der) for x in ("lattice", "wheel", "steel", "wood", "vane"))
    n = md.near
    put(n, tower(b0, b1, H, 4, lk))
    if der:
        box(n, -0.9, 0.9, H, H + 0.12, -0.9, 0.1, wd)
    else:
        box(n, -0.9, 0.9, H, H + 0.12, -0.9, 0.9, wd)
        box(n, -0.03, 0.03, 0.5, H, -0.03, 0.03, st, top=False)
    box(n, -0.25, 0.25, H + 0.12, H + 0.9, -0.4, 0.5, st)
    disc(n, wh, (0, H + 0.85, 0.75), 1.5)

    def tail(st, vn):
        t = Mesh()
        box(t, -0.05, 0.05, H + 0.5, H + 0.6, -2.6, -0.4, st, bottom=True)
        t.face([V((0, H + 0.15, -3.6)), V((0, H + 0.15, -2.3)), V((0, H + 1.15, -2.3)), V((0, H + 1.15, -3.6))],
               [(0, 0), (1, 0), (1, 1), (0, 1)], vn, V((1, 0, 0)))
        return t
    put(n, tail(st, vn), rot(rz=-18, ry=25) if der else None, pivot=(0, H + 0.55, -0.4))
    put(md.far, tower(b0, b1, H, 4, lk, whole=True))
    disc(md.far, wh, (0, H + 0.85, 0.75), 1.5, n=8)
    md.cols += [col_frustum(b0, b1, 0, H), col_box(-1.5, 1.5, H, H + 2.4, -0.4, 0.9)]
    # The wreck: the tower folded over off its torn legs, the wheel on the ground.
    W, lk, st, wd = md.wreck, M["lattice"], M["steel"], M["wood"]
    scorch(W, (-b0, b0, -b0, b0))
    put(W, tower(b0, b1, H - 1.2, 4, lk), rot(rz=-86), t=(0.4, 0.15, 0), pivot=(b0, 0, 0))
    for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        box(W, x * 1.5 - 0.06, x * 1.5 + 0.06, 0, rng.uniform(0.6, 1.4), z * 1.5 - 0.06, z * 1.5 + 0.06, st)
    wheel = Mesh()
    disc(wheel, M["wheel"], (0, 0, 0), 1.5)
    put(W, wheel, rot(rx=-78, ry=20), t=(H + 1.5, 0.35, 1.8))
    md.debris += [moved(tail(st, M["vane"]), rot(rz=90, ry=140), t=(4.5, -H + 0.6, 3.5), pivot=(0, H + 0.55, -1.5)),
                  plank(wd, 1.8, 0.3, 0.08, rot(ry=30, rz=8), (6.5, 0.2, -2.5)),
                  plank(wd, 1.8, 0.3, 0.08, rot(ry=-50), (9.0, 0.05, 2.6)),
                  plank(st, 0.9, 0.5, 0.5, rot(ry=15, rz=60), (H + 0.5, 0.35, -1.2)),
                  plank(st, 1.6, 0.06, 0.06, rot(ry=75), (3.0, 0.03, -1.8))]
    put(md.wreck_far, tower(b0, b1, H - 1.2, 4, lk, whole=True), rot(rz=-86), t=(0.4, 0.15, 0), pivot=(b0, 0, 0))
    md.wreck_cols.append(col_box(-1.6, H + 1.2, 0, 1.6, -1.6, 1.6))
    return md


def dented_bin(m, r, h, cone, k, rng, n=12, phase=-15):
    """The derelict bin's wall and roof: the 12-sided wall in three bands, three dents pushed in on the side away
    from the door and the hole, and a roof sagging off its centre."""
    rows = [0.0, h / 3, 2 * h / 3, h]
    push = np.zeros((len(rows), n))
    # Corners 6 to 11 face away from the door (about 90 degrees) and the hole (30), so neither patch sinks.
    for i0 in rng.choice(np.arange(6, 12), 3, replace=False):
        j0, d = int(rng.integers(1, 3)), rng.uniform(0.5, 0.9)
        push[j0, i0] += d
        for j, i, s in ((j0, i0 - 1, 0.4), (j0, (i0 + 1) % n, 0.4), (j0 - 1, i0, 0.35), (j0 + 1, i0, 0.35)):
            if j > 0:
                push[j, i % n] += d * s
    ang = [math.radians(phase) + 2 * math.pi * i / n for i in range(n)]
    ring = [[(math.cos(a) * (r - push[j, i]), y, math.sin(a) * (r - push[j, i])) for i, a in enumerate(ang)] for j, y in enumerate(rows)]
    for j in range(len(rows) - 1):
        for i in range(n):
            a, b, c, d = ring[j][i], ring[j][(i + 1) % n], ring[j + 1][(i + 1) % n], ring[j + 1][i]
            out = (math.cos(ang[i]) + math.cos(ang[(i + 1) % n]), 0, math.sin(ang[i]) + math.sin(ang[(i + 1) % n]))
            poly(m, [a, b, c], k, out)
            poly(m, [a, c, d], k, out)
    apex = (0.35, h + cone - 0.35, -0.2)
    for i in range(n):
        a, b = ring[-1][i], ring[-1][(i + 1) % n]
        poly(m, [a, b, apex], k, ((a[0] + b[0]) / 2, r * 0.6, (a[2] + b[2]) / 2))


def grain_bin(der=False, seed="grain_bin"):
    """One round corrugated bin, 6 m across, 5.5 m to the eave, a shallow cone roof; D7 stands two
    to four in a row."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    r, h, cone = 3.0, 5.5, 1.5
    gk, sk = mat("galvanised", der), mat("steel", der)
    n = md.near
    if der:
        dented_bin(n, r, h, cone, gk, rng)
    else:
        cylinder(n, 0, 0, r, 0, h, 12, gk, top=gk, cone=cone, phase=-15)
    if not der:
        box(n, -0.3, 0.3, h + cone - 0.25, h + cone + 0.2, -0.3, 0.3, gk)
    patch(n, sk, (0, 1.1, r * math.cos(math.radians(15))), (0, 0, 1), 0.8, 1.4)
    if der:
        a = math.radians(30)
        patch(n, M["hole"], (r * 0.95 * math.cos(a), 3.4, r * 0.95 * math.sin(a)), (math.cos(a), 0, math.sin(a)), 1.3, 1.1, lift=0.05)
    cylinder(md.far, 0, 0, r, 0, h, 6, gk, top=gk, cone=cone)
    md.cols.append(col_cyl(0, 0, r, 0, h, 8, cone))
    # The wreck: a crushed stub torn at the top, its cone fallen beside it, sheets blown off.
    W, gk = md.wreck, M["galvanised"]
    scorch(W, (-r, r, -r, r))
    cylinder(W, 0, 0, r, 0, 3.2, 12, gk, inner=CH, tops=rng.uniform(1.0, 3.2, 12).tolist())
    c = Mesh()
    cylinder(c, 0, 0, r, 0, 0.01, 12, CH, top=gk, cone=cone)
    md.debris.append(moved(c, rot(rx=18, ry=30), (r + 2.0, 0.5, 1.5)))
    md.debris += scatter(rng, (-r, r, -r, r), [gk, CH], 3)
    cylinder(md.wreck_far, 0, 0, r, 0, 2.0, 6, gk, top=CH)
    md.wreck_cols.append(col_cyl(0, 0, r, 0, 2.5, 8))
    return md


# ---- the grain town

def elevator_timber(seed="elevator_timber"):
    """A timber country elevator: a 17 m bin house, a headhouse to 26.5 m, a driveway shed beside
    it, board walls with a girt band and tin roofs (elevator-02)."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    ek, tk = M["elevator_boards"], M["tin"]
    main = [(-5, 0), (5, 0), (5, 17), (0, 19), (-5, 17)]
    head = [(-3, 17), (3, 17), (3, 25), (0, 26.5), (-3, 25)]
    shed = [(-11, 0), (-5, 0), (-5, 5), (-8, 6.5), (-11, 5)]
    n = md.near
    prism(n, main, -6, 6, ek, tk)
    prism(n, head, -4, 4, ek, tk)
    prism(n, shed, -4.5, 4.5, ek, tk)
    patch(n, M["window"], (0, 13, 6), (0, 0, 1), 0.8, 1.2)
    patch(n, M["window"], (0, 22, 4), (0, 0, 1), 0.8, 1.2)
    patch(n, M["opening"], (-8, 2.0, 4.5), (0, 0, 1), 3.6, 4.0)
    F = md.far
    prism(F, main, -6, 6, ek, tk)
    box(F, -3, 3, 17, 25.5, -4, 4, ek)
    md.cols += [col_prism(main, -6, 6), col_box(-3, 3, 17, 26.5, -4, 4), col_prism(shed, -4.5, 4.5)]
    # The wreck: the bin house torn down to its lower floors, the shed to its sill, and the
    # headhouse shaft broken off and leaning out over them.
    W = md.wreck
    scorch(W, (-11, 5, -6, 6))
    low_walls(W, (-5, 5, -6, 6), 1.5, 5.5, ek, rng, segs=5)
    low_walls(W, (-11, -5, -4.5, 4.5), 0.2, 2.0, ek, rng, skip=(1,))
    shaft = Mesh()
    box(shaft, -3, 3, 0, 13, -4, 4, ek, top=False)
    prism(shaft, [(-3, 13), (3, 13), (3, 13.01), (0, 14.5), (-3, 13.01)], -4, 4, ek, tk)
    lean = (rot(rz=-24, ry=8), (0, 4.0, 0), (3, 0, 0))
    put(W, shaft, *lean)
    rubble(W, -1, 0, 3.5, 2.5, rng)
    md.debris += scatter(rng, (-5, 5, -6, 6), [ek, tk, CH], 8, 1.3)
    far_plate(md, (-5, 5, -6, 6), 4.0)
    md.wreck_cols += [col_box(-5, 5, 0, 4.5, -6, 6), col_box(-3, 3, 0, 14.5, -4, 4, *lean)]
    return md


def elevator_concrete(seed="elevator_concrete", sign="coop_sign"):
    """A concrete elevator: three 7 m silos 30 m tall in a row, stained and banded in red paint near the top,
    a gallery across their tops carrying the co-op's name board on both sides, a headhouse over it, and a
    ladder up the cusp between two silos (elevator-01, -02)."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    ck, sk, bk, r, h, xs = M["concrete"], M["silo_concrete"], M["band_paint"], 3.5, 30.0, (-7.0, 0.0, 7.0)
    n = md.near
    for x in xs:
        cylinder(n, x, 0, r, 0, h, 12, sk, top=ck)
        cylinder(md.far, x, 0, r, 0, h, 6, sk, top=ck)
        md.cols.append(col_cyl(x, 0, r, 0, h, 8))
        # Two painted bands, standing a few centimetres proud of the wall so they never fight it.
        for y0, y1 in ((26.4, 28.4), (25.2, 25.7)):
            cylinder(n, x, 0, r + 0.04, y0, y1, 12, bk)
        cylinder(md.far, x, 0, r + 0.06, 26.4, 28.4, 6, bk)
    # The gallery stands proud of the headhouse, so neither face of the name board is hidden.
    for m in (n, md.far):
        box(m, -9.5, 9.5, h, h + 3, -3.2, 3.2, ck)
        box(m, -2.5, 2.5, h + 3, h + 9, -2.5, 2.5, ck)
        for z in (3.2, -3.2):
            patch(m, M[sign], (0, h + 1.5, z), (0, 0, np.sign(z)), 17.0, 2.4)
    patch(n, M["window"], (0, h + 6.5, 2.5), (0, 0, 1), 0.8, 1.2)
    # The ladder: one cut-out quad in the cusp between the left and middle silos, a rung every 0.6 m.
    poly(n, [(-3.75, 0.3, 2.0), (-3.25, 0.3, 2.0), (-3.25, h, 2.0), (-3.75, h, 2.0)], M["ladder"], (0, 0, 1), size=(0.5, 0.6))
    md.cols += [col_box(-9.5, 9.5, h, h + 3, -3.2, 3.2), col_box(-2.5, 2.5, h + 3, h + 9, -2.5, 2.5)]
    W = md.wreck
    scorch(W, (-10.5, 10.5, -3.5, 3.5))
    for x, (lo, hi) in zip(xs, ((14, 22), (5, 11), (9, 18))):
        cylinder(W, x, 0, r, 0, hi, 12, sk, inner=CH, tops=rng.uniform(lo, hi, 12).tolist())
        cylinder(md.wreck_far, x, 0, r, 0, lo, 6, ck, top=CH)
        md.wreck_cols.append(col_cyl(x, 0, r, 0, lo, 8))
    hh = Mesh()
    box(hh, -2.5, 2.5, 0, 8, -3, 3, ck, bottom=True)
    put(W, hh, rot(rz=95, ry=-20), t=(2.0, 2.6, 7.5))
    md.debris += [plank(ck if i % 2 else CH, rng.uniform(1.8, 3.0), rng.uniform(1.2, 2.0), 0.3,
                        rot(rng.uniform(-8, 8), rng.uniform(0, 360), rng.uniform(-10, 10)),
                        (rng.uniform(-11, 11), 0.35, rng.choice((-1, 1)) * rng.uniform(4.0, 6.5))) for i in range(7)]
    return md


def store(kind="a", seed=None):
    """A false-front store: a gabled body behind a square front taller than its roof, shop windows,
    a door and a blank sign (town-01). b has a raised centre and a porch, c two storeys."""
    rng = np.random.default_rng(zlib.crc32((seed or "store_" + kind).encode()))
    md = Model()
    wall = {"a": "white_boards", "b": "ochre_boards", "c": "green_boards"}[kind]
    wk, rk, pk = M[wall], M["tin"], M["white_boards"]
    hw, d = (3.5, 14.0) if kind != "c" else (4.0, 15.0)
    eave = 7.5 if kind == "c" else 4.2
    ftop = eave + 2.2
    body = [(-hw, 0), (hw, 0), (hw, eave), (0, eave + 1.2), (-hw, eave)]
    n = md.near
    zf = d / 2
    fz = zf + 0.25
    prism(n, body, -zf, zf, wk, rk, ends=(True, False))
    box(n, -hw - 0.15, hw + 0.15, 0, ftop, zf, fz, wk)
    if kind == "b":
        box(n, -hw * 0.4, hw * 0.4, ftop, ftop + 0.9, zf, fz, wk)
    for x in (-2.0, 2.0):
        patch(n, M["shopwindow"], (x * hw / 3.5, 1.7, fz), (0, 0, 1), 2.1, 1.9)
    patch(n, M["door"], (0, 1.1, fz), (0, 0, 1), 1.0, 2.2)
    patch(n, M["sign"], (0, ftop - 1.0 if kind == "c" else eave + 0.7, fz), (0, 0, 1), 2 * hw - 1.0, 0.9)
    if kind == "c":
        for x in (-2.2, 0, 2.2):
            patch(n, M["window"], (x, 5.2, fz), (0, 0, 1), 0.9, 1.4)
    for z in (-3.0, 3.0):
        patch(n, M["window"], (hw, 1.8, z), (1, 0, 0), 0.9, 1.4)
    if kind in "bc":
        box(n, -hw - 0.15, hw + 0.15, 3.3, 3.45, fz, fz + 2.6, rk, bottom=True)
        for x in (-hw, 0, hw):
            box(n, x - 0.08, x + 0.08, 0, 3.3, fz + 2.35, fz + 2.5, pk, top=False)
    F = md.far
    prism(F, body, -zf, zf, wk, rk, ends=(True, False))
    box(F, -hw - 0.15, hw + 0.15, 0, ftop, zf, fz, wk)
    md.cols += [col_box(-hw, hw, 0, eave + 1.2, -zf, zf), col_box(-hw - 0.15, hw + 0.15, 0, ftop, zf, fz)]
    # The wreck: the false front fallen flat on its face into the street in two pieces, the body
    # burnt down to low walls with its roof fallen in.
    W = md.wreck
    rect = (-hw, hw, -zf, fz)
    scorch(W, rect)
    low_walls(W, rect, 0.1, 0.45 * eave, wk, rng, segs=5)
    split = ftop * 0.55
    lower, upper = Mesh(), Mesh()
    box(lower, -hw - 0.15, hw + 0.15, 0, split, -0.25, 0, wk, bottom=True)
    box(upper, -hw - 0.15, hw + 0.15, 0, ftop - split, -0.25, 0, wk, bottom=True)
    R1 = rot(rx=84)
    put(W, lower, R1, t=(0, 0.1, fz + 0.25))
    end = R1 @ V((0, split, 0)) + V((0, 0.1, fz + 0.25))
    put(W, upper, rot(rx=80, ry=5, rz=3), t=(0.3, 0.15, end[2] + 0.4))
    slab(W, rk, 2 * hw * 0.8, d * 0.45, rot(rng.uniform(-8, 8), 0, 18), (0, 1.0, -zf * 0.3))
    if kind in "bc":
        slab(W, rk, 2 * hw, 2.4, rot(rx=-8, ry=4), (hw + 2.0, 0.6, fz + 1.5))
        md.debris += [plank(pk, 3.3, 0.16, 0.16, rot(ry=rng.uniform(0, 180)), (x + rng.uniform(-1, 1), 0.08, fz + 3.5))
                      for x in (-hw, 0, hw)]
    rubble(W, 0, 0, hw * 0.6, 1.2, rng)
    md.debris += scatter(rng, rect, [wk, rk, CH], 6)
    far_plate(md, rect, 1.0)
    box(md.wreck_far, -hw, hw, 0, 0.5, fz, fz + ftop, wk)
    md.wreck_cols += [col_box(-hw, hw, 0, 1.5, -zf, fz), col_box(-hw - 0.15, hw + 0.15, 0, 0.6, fz, fz + ftop)]
    return md


def hip_roof(m, x0, x1, z0, z1, y0, rise, k):
    """A hipped roof over a rectangle, its ridge along the longer side."""
    turned = (z1 - z0) < (x1 - x0)
    if turned:
        x0, x1, z0, z1 = z0, z1, x0, x1
    hw = (x1 - x0) / 2
    cx = (x0 + x1) / 2
    r0, r1 = (cx, y0 + rise, z0 + hw), (cx, y0 + rise, z1 - hw)
    faces = [([(x0, y0, z0), (x0, y0, z1), r1, r0], (-1, 1, 0)), ([(x1, y0, z0), (x1, y0, z1), r1, r0], (1, 1, 0)),
             ([(x0, y0, z0), (x1, y0, z0), r0], (0, 1, -1)), ([(x0, y0, z1), (x1, y0, z1), r1], (0, 1, 1))]
    sub = Mesh()
    for pts, out in faces:
        poly(sub, pts, k, out)
    put(m, sub, rot(ry=90) if turned else None)


def town_house_a(seed="town_house_a"):
    """A one-storey town house under a hipped roof."""
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    wk, rk = M["white_boards"], M["shingle"]
    x0, x1, z0, z1, eave = -4.0, 4.0, -5.0, 5.0, 3.2
    n = md.near
    box(n, x0, x1, 0, eave, z0, z1, wk, top=False)
    hip_roof(n, x0 - 0.3, x1 + 0.3, z0 - 0.3, z1 + 0.3, eave, 2.6, rk)
    box(n, 1.2, 1.8, eave + 0.8, eave + 3.4, -1.0, -0.4, M["brick"])
    patch(n, M["door"], (1.5, 1.1, z1), (0, 0, 1), 1.0, 2.2)
    for p, out in (((-2.0, 1.7, z1), (0, 0, 1)), ((x1, 1.7, -2.5), (1, 0, 0)), ((x1, 1.7, 2.5), (1, 0, 0)),
                   ((x0, 1.7, -2.5), (-1, 0, 0)), ((x0, 1.7, 2.5), (-1, 0, 0)), ((-2.0, 1.7, z0), (0, 0, -1)),
                   ((2.0, 1.7, z0), (0, 0, -1))):
        patch(n, M["window"], p, out, 0.9, 1.4)
    F = md.far
    box(F, x0, x1, 0, eave, z0, z1, wk, top=False)
    hip_roof(F, x0 - 0.3, x1 + 0.3, z0 - 0.3, z1 + 0.3, eave, 2.6, rk)
    md.cols.append(col_box(x0, x1, 0, eave + 2.6, z0, z1))
    corner_wreck(md, (x0, x1, z0, z1), eave, wk, rk, rng, (1.5, -0.7, eave + 3.4))
    return md


# ---- pirate props (every map: canvas, wood and char only)

def tent_wall(seed="tent_wall"):
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    ck, wd = M["canvas"], M["wood"]
    prof = [(-2.15, 0), (2.15, 0), (2.15, 1.4), (0, 3.0), (-2.15, 1.4)]
    prism(md.near, prof, -2.5, 2.5, ck, ck)
    patch(md.near, M["flap"], (0, 1.1, 2.5), (0, 0, 1), 1.2, 2.2)
    for z in (-2.5, 2.5):
        box(md.near, -0.04, 0.04, 2.95, 3.3, z - 0.04, z + 0.04, wd)
    prism(md.far, prof, -2.5, 2.5, ck, ck)
    md.cols.append(col_prism(prof, -2.5, 2.5))
    # The wreck: the back upright snapped, the ridge pole run down from the front upright to the
    # ground, the canvas draped over it, half of it burnt.
    W = md.wreck
    scorch(W, (-2.15, 2.15, -2.5, 2.5), s=1.1)
    a, b = V((0, 2.85, 2.4)), V((0.3, 0.3, -2.4))
    beam(W, (0, 0, 2.4), (0, 2.95, 2.4), wd, 0.08)
    beam(W, a, b, wd, 0.08)
    for s in (-1, 1):
        g0, g1 = V((s * 2.4, 0.05, 2.6)), V((s * 2.1, 0.05, -2.5))
        mid_r, mid_g = (a + b) / 2, (g0 + g1) / 2
        poly(W, [g0, a, mid_r, mid_g], ck, (s, 1, 0))
        poly(W, [mid_g, mid_r, b, g1], CH if s > 0 else ck, (s, 1, 0))
    poly(W, [(-2.4, 0.05, 2.6), (2.4, 0.05, 2.6), a], CH, (0, 0.3, 1))
    md.debris += [plank(wd, 1.6, 0.08, 0.08, rot(ry=70, rz=6), (-1.2, 0.15, -2.8))]
    md.debris += scatter(rng, (-2.15, 2.15, -2.5, 2.5), [ck, CH], 3, big=0.5)
    far_plate(md, (-2.15, 2.15, -2.5, 2.5), 0.8)
    md.wreck_cols.append(col_box(-2.4, 2.4, 0, 1.2, -2.5, 2.5))
    return md


def tent_bell(seed="tent_bell"):
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    ck, wd = M["canvas"], M["wood"]
    cylinder(md.near, 0, 0, 2.6, 0, 0.7, 12, ck, top=ck, cone=2.6, phase=-15)
    patch(md.near, M["flap"], (0, 0.36, 2.6 * math.cos(math.radians(15))), (0, 0, 1), 0.9, 0.66)
    box(md.near, -0.04, 0.04, 3.2, 3.6, -0.04, 0.04, wd)
    cylinder(md.far, 0, 0, 2.6, 0, 0.7, 8, ck, top=ck, cone=2.6)
    md.cols.append(col_cyl(0, 0, 2.6, 0, 0.7, 8, 2.6))
    # The wreck: the centre pole leaning, the canvas slumped over it in a lopsided cone, burnt in places.
    W = md.wreck
    scorch(W, (-2.6, 2.6, -2.6, 2.6), s=1.1)
    tip = V((1.1, 1.9, 0.5))
    beam(W, (0, 0, 0), tip + V((0.25, 0.45, 0.11)), wd, 0.08)
    ring = [V((2.7 * rng.uniform(0.85, 1.1) * math.cos(t) + 0.3, 0.05, 2.7 * rng.uniform(0.85, 1.1) * math.sin(t)))
            for t in np.linspace(0, 2 * math.pi, 11)[:-1]]
    for i in range(10):
        p, q = ring[i], ring[(i + 1) % 10]
        poly(W, [p, q, tip], CH if rng.uniform() < 0.4 else ck, (p + q) / 2 - V((0.3, -1.5, 0)))
    md.debris += scatter(rng, (-2.6, 2.6, -2.6, 2.6), [ck, CH], 3, big=0.5)
    far_plate(md, (-2.6, 2.6, -2.6, 2.6), 0.8)
    md.wreck_cols.append(col_box(-2.7, 2.7, 0, 1.2, -2.7, 2.7))
    return md


def crate_box(m, s, R=None, at=(0, 0, 0)):
    c = Mesh()
    box(c, -s / 2, s / 2, 0, s, -s / 2, s / 2, M["crate"])
    put(m, c, R, at)


def split_crate(md, s, rng, at, R=None):
    """A crate burst along its boards: a charred floor, two sides fallen outward, the others and
    the lid split into loose boards (debris)."""
    W, x, z = md.wreck, at[0], at[1]
    sub = Mesh()
    poly(sub, [(-s / 2, 0.04, -s / 2), (s / 2, 0.04, -s / 2), (s / 2, 0.04, s / 2), (-s / 2, 0.04, s / 2)], CH, UP)
    panel = Mesh()
    box(panel, -s / 2, s / 2, 0, s, -0.04, 0, M["crate"], bottom=True)
    put(sub, panel, rot(rx=-rng.uniform(40, 70)), t=(0, 0, -s / 2))
    put(sub, panel, rot(ry=-90) @ rot(rx=-rng.uniform(55, 85)), t=(s / 2, 0, 0))
    put(W, sub, R, (x, 0, z))
    for i in range(5):
        a = rng.uniform(0, 2 * math.pi)
        r = s * rng.uniform(0.6, 1.2)
        md.debris.append(plank(M["crate"] if i % 2 else CH, s, s / 3 - 0.02, 0.04,
                               rot(rng.uniform(-5, 5), rng.uniform(0, 360), rng.uniform(-10, 10)),
                               (x + r * math.cos(a), 0.06, z + r * math.sin(a))))


def crate(seed="crate"):
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    s = 1.2
    crate_box(md.near, s)
    crate_box(md.far, s)
    md.cols.append(col_box(-s / 2, s / 2, 0, s, -s / 2, s / 2))
    scorch(md.wreck, (-s / 2, s / 2, -s / 2, s / 2))
    split_crate(md, s, rng, (0, 0))
    box(md.wreck_far, -0.6, 0.6, 0, 0.4, -0.6, 0.6, CH)
    md.wreck_cols.append(col_box(-0.6, 0.6, 0, 0.5, -0.6, 0.6))
    return md


STACK = [(1.2, -1.3, 0, 0, 3), (1.2, 0, 0, 0.1, -4), (1.2, 1.3, 0, -0.1, 6), (0.9, -0.65, 1.2, 0.1, 10),
         (1.2, 0.6, 1.2, 0, -8), (0.9, 0.3, 2.4, 0.2, 20), (0.8, -2.4, 0, 0.9, 35)]


def crate_stack(seed="crate_stack"):
    rng = np.random.default_rng(zlib.crc32(seed.encode()))
    md = Model()
    for s, x, y, z, ry in STACK:
        crate_box(md.near, s, rot(ry=ry), (x, y, z))
        md.cols.append(col_box(-s / 2, s / 2, 0, s, -s / 2, s / 2, rot(ry=ry), (x, y, z)))
    box(md.far, -1.95, 1.95, 0, 1.2, -0.6, 0.6, M["crate"])
    box(md.far, -1.1, 1.2, 1.2, 2.4, -0.5, 0.6, M["crate"])
    box(md.far, -0.15, 0.75, 2.4, 3.3, -0.25, 0.65, M["crate"])
    W = md.wreck
    rect = (-2.8, 1.95, -0.7, 1.3)
    scorch(W, rect)
    crate_box(W, 1.2, rot(ry=14), (-1.0, 0, 0.2))
    crate_box(W, 0.9, rot(rx=90, ry=40), (1.4, 0.45, 0.9))
    split_crate(md, 1.2, rng, (0.4, -0.1), rot(ry=-6))
    split_crate(md, 0.9, rng, (-2.2, 0.8), rot(ry=30))
    far_plate(md, rect, 0.9)
    md.wreck_cols.append(col_box(-2.7, 2.0, 0, 1.2, -0.7, 1.4))
    return md


# ---- the table: file name to (builder, row label, has a derelict variant)

MODELS = [
    ("house", lambda der: house(der), "Farmhouse", True),
    ("barn", lambda der: barn(der), "Gambrel barn", True),
    ("windmill", lambda der: windmill(der), "Windmill", True),
    ("grain_bin", lambda der: grain_bin(der), "Grain bin", True),
    ("big_barn", lambda der: big_barn(), "Fly-through barn", False),
    ("elevator_timber", lambda der: elevator_timber(), "Timber elevator", False),
    ("elevator_concrete", lambda der: elevator_concrete(), "Concrete elevator", False),
    # Its other painted names (GeneratedModels.ElevatorNames): the same seed, so the same shape and wreck.
    ("elevator_concrete_2", lambda der: elevator_concrete(sign="coop_sign_2"), "Concrete elevator 2", False),
    ("elevator_concrete_3", lambda der: elevator_concrete(sign="coop_sign_3"), "Concrete elevator 3", False),
    ("elevator_concrete_4", lambda der: elevator_concrete(sign="coop_sign_4"), "Concrete elevator 4", False),
    ("store_a", lambda der: store("a"), "Store A", False),
    ("store_b", lambda der: store("b"), "Store B (porch)", False),
    ("store_c", lambda der: store("c"), "Store C (2 storeys)", False),
    ("town_house_a", lambda der: town_house_a(), "Town house A (hip)", False),
    ("town_house_b", lambda der: house(seed="town_house_b", w=8.0, d=7.0, eave=4.8, ridge=7.0, wall="green_boards", porch=True),
     "Town house B (porch)", False),
    ("tent_wall", lambda der: tent_wall(), "Wall tent", False),
    ("tent_bell", lambda der: tent_bell(), "Bell tent", False),
    ("crate", lambda der: crate(), "Crate", False),
    ("crate_stack", lambda der: crate_stack(), "Crate stack", False),
]


# ---- Blender: materials, export, renders

def materials(out_dir):
    """Writes every texture to <out_dir>/<stem>.png.bin and returns the Blender materials."""
    mats = []
    for name, _, paint in MATS:
        img = paint()
        stem = name.split(".")[0]
        u8 = (np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)
        vb.write_png(os.path.join(out_dir, stem + ".png.bin"), u8)
        rgba = img if img.shape[2] == 4 else np.concatenate([img, np.ones(img.shape[:2] + (1,))], axis=2)
        bimg = vb.make_image(stem, rgba[::-1])
        if name.endswith(".cutout"):
            m = vb.atlas_material(name, bimg)
        else:
            m = bpy.data.materials.new(name)
            m.use_nodes = True
            m.use_backface_culling = True
            bsdf = next(nd for nd in m.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
            bsdf.inputs["Roughness"].default_value = 0.9
            tex = m.node_tree.nodes.new("ShaderNodeTexImage")
            tex.image = bimg
            m.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        mats.append(m)
    return mats


def objects(md, mats, col_mat, wreck=True):
    objs = [cb.to_object("near0", md.near, 0, mats), cb.to_object("far", md.far, 0, mats)]
    objs += [cb.to_object("collision%d" % i, c, 0, col_mat) for i, c in enumerate(md.cols)]
    if wreck:
        objs += [cb.to_object("wreck_near0", md.wreck, 0, mats), cb.to_object("wreck_far", md.wreck_far, 0, mats)]
        objs += [cb.to_object("debris%d" % i, d, 0, mats) for i, d in enumerate(md.debris)]
        objs += [cb.to_object("wreck_collision%d" % i, c, 0, col_mat) for i, c in enumerate(md.wreck_cols)]
    return objs


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.join(HERE, "models"))
    p.add_argument("--only", nargs="*", help="model names to write")
    p.add_argument("--render", help="folder for the montage cells (a plains/ folder is made in it)")
    p.add_argument("--data-root")
    p.add_argument("--chapter")
    return p.parse_args(argv)


def main():
    args = parse_args()
    vb.reset_scene()
    os.makedirs(args.out, exist_ok=True)
    mats = materials(args.out)
    col_mat = bpy.data.materials.new("collision")
    built = {}
    for name, build, label, has_der in MODELS:
        if args.only and name not in args.only:
            continue
        for der in ((False, True) if has_der else (False,)):
            md = build(der)
            fname = name + ("_derelict" if der else "")
            objs = objects(md, mats, col_mat, wreck=not der)
            path = cb.export(objs, args.out, "", fname, image_format="NONE")
            print("PLAINS %s: near0 %d, far %d, collision %d hull(s)%s; %s (%d bytes)" % (
                fname, md.near.triangles(), md.far.triangles(), len(md.cols),
                "" if der else "; wreck_near0 %d, wreck_far %d, debris %d piece(s) %d, wreck_collision %d" % (
                    md.wreck.triangles(), md.wreck_far.triangles(), len(md.debris),
                    sum(d.triangles() for d in md.debris), len(md.wreck_cols)),
                path, os.path.getsize(path)))
            # Frees the node names for the next file; the renders read the role after the bar.
            for o in objs:
                o.name = fname + "|" + o.name
            built[fname] = objs
    if args.render:
        import plains_render
        plains_render.render_all(built, os.path.join(args.render, "plains"), PASSAGE_W, PASSAGE_H)


main()
