"""The ridge-and-valley biome's farms, lumber camps and pirate hideouts, 1930s Pennsylvania and
Virginia: a valley farmstead (a stone farmhouse in two paints, a level bank barn with its earth ramp,
the springhouse, corn crib, silo, chicken house, wagon shed with its hay wagon, the pump and trough,
a worm fence and a post-and-wire fence with a gate); a lumber camp (the sawmill with its boiler
house and stack, log decks, lumber stacks, the bunkhouse, the cookhouse, the stable, an A-frame log
loader and a log car); and a hideout at a dead mine (the collapsed tipple, the boarded mine portal in
its hillside, a moonshine still, a camouflaged plane shelter, a fuel dump, a lookout and a radio
mast). farm_town.py's tents and crates stand in a hideout as they are; its dirt strip is ground.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species farms.
Writes models/<model>.glb.bin and each model's <model>.jpg.bin, _n and _wreck as coal_town.py
does, on its blocks and photo bake. It never rewrites another generator's files; --only names the
models to write. farmhouse_2 holds only near0, far and collision*: its wreck is farmhouse's.

Each model is a destructible with a wreck and a far stand-in. A group stands about one point
(FARMSTEAD, CAMP, HIDEOUT), each part in the group's frame at an (x, z) offset with no turn;
GeneratedKits.Groups holds the same offsets. The sawmill file adds smoke0 at its stack's mouth.
Frames, metres, Y up, the front facing +Z, the origin at the foot's middle.
"""

import argparse
import math
import os
import shutil
import sys
import tempfile
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "model_kit"))
sys.path.insert(0, HERE)
import coal_town as A  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import (V, Model, Mesh, beam, box, col_box, col_cyl, col_prism, cylinder, door, face_on,  # noqa: E402
                       gable_roof, moved, obox, poly, prism, put, railing, rot, scatter, slab, stairs, window)

cb = K.cb
bpy = cb.bpy
vb = cb.vb
UP = np.array((0.0, 1.0, 0.0))

# The coal-town table, then this set's photos (MATERIALS.md). A GEN: asset is drawn here.
MATS = A.MATS + [
    ("fieldstone", "old_stone_wall", 2.0, (1.02, 1.0, 0.97), None, 0.0),
    ("tanstone", "rustic_stone_wall", 1.52, (1.0, 1.0, 1.0), None, 0.0),
    ("dressed", "stone_block_wall", 2.1, (1.45, 1.42, 1.36), None, 0.0),
    ("barn_red", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.50, 0.21, 0.14), 0.72),
    ("tin_brown", "rusty_corrugated_iron", 2.0, (1.0, 1.0, 1.0), (0.38, 0.28, 0.20), 0.7),
    ("limewash", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.84, 0.83, 0.78), 0.9),
    ("corn", "withered_grass", 2.0, (1.0, 1.0, 1.0), (0.78, 0.56, 0.16), 0.9),
    ("hay", "withered_grass", 2.0, (1.0, 0.92, 0.62), None, 0.0),
    ("earth", "gravel_stones", 2.0, (0.66, 0.53, 0.38), None, 0.0),
    ("sod", "withered_grass", 2.0, (1.0, 1.0, 1.0), (0.36, 0.38, 0.20), 0.8),
    ("bark", "bark_brown_02", 1.0, (0.78, 0.64, 0.50), None, 0.0),
    ("log_end", "GEN:rings", None, (1.0, 1.0, 1.0), None, 0.0),
    ("stack_ends", "GEN:stack", 1.2, (1.0, 1.0, 1.0), None, 0.0),
    ("lumber", "weathered_planks", 2.0, (1.35, 1.18, 0.95), None, 0.0),
    ("sawdust", "wood_chips", 2.0, (1.45, 1.32, 1.12), None, 0.0),
    ("brush", "forest_leaves_03", 2.3, (0.8, 1.0, 0.62), None, 0.0),
    ("copper", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.62, 0.36, 0.20), 0.85),
    ("canvas", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.40, 0.38, 0.28), 0.92),
    ("drum_red", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.48, 0.21, 0.14), 0.85),
    ("drum_olive", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.36, 0.38, 0.25), 0.85),
    ("drum_grey", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.46, 0.47, 0.45), 0.8),
    ("crock", None, 1.0, (0.50, 0.42, 0.30), None, 0.0),
    # Board gaps, missing boards and dark openings: a shade, not black.
    ("shade", None, 1.0, (0.07, 0.062, 0.055), None, 0.0),
    ("saw", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.62, 0.62, 0.60), 0.7),
    ("water", None, 1.0, (0.06, 0.08, 0.08), None, 0.0),
]
M = {name: i for i, (name, *_) in enumerate(MATS)}
CH = M["char"]
K.configure([t for _, _, t, *_ in MATS], CH)
TM, ST, GL, BRK, TIN = M["timber"], M["steel"], M["glass"], M["brick"], M["tin"]
FS, DR, SH, BA, LE, EA = M["fieldstone"], M["dressed"], M["shade"], M["bark"], M["log_end"], M["earth"]
GREY, BRUSH = M["batten_grey"], M["brush"]

# The groups: each part's (x, z) in the group's frame, the first at the origin. GeneratedKits.Groups
# holds the same, with farm_town.py's tents and crates added to the hideout.
FARMSTEAD = {"farmhouse": (0.0, 0.0), "bank_barn": (-4.0, -46.0), "springhouse": (15.0, 7.0),
             "pump_trough": (9.0, -11.0), "silo": (17.0, -42.0), "corn_crib": (24.0, -22.0),
             "wagon_shed": (-28.0, -22.0), "chicken_house": (-22.0, 4.0), "fence_split": (-14.0, 22.0),
             "fence_wire": (14.0, 22.0)}
CAMP = {"sawmill": (0.0, 0.0), "log_deck": (-34.0, 2.0), "log_loader": (-34.0, -14.0), "log_car": (-30.0, -26.0),
        "lumber_stacks": (8.0, 30.0), "bunkhouse": (-14.0, 50.0), "cookhouse": (10.0, 52.0), "camp_stable": (34.0, 46.0)}
HIDEOUT = {"tipple_ruin": (0.0, 0.0), "mine_portal": (-6.0, -42.0), "still": (-32.0, 18.0),
           "plane_shelter": (46.0, 38.0), "fuel_dump": (72.0, 16.0), "lookout": (-26.0, -16.0),
           "radio_mast": (16.0, -24.0)}
# farm_town.py's models a hideout borrows, at their offsets (GeneratedKits.Groups; the renders stand their files).
HIDEOUT_TENTS = {"tent_wall": (-6.0, 26.0), "tent_bell": (8.0, 30.0), "crate_stack": (24.0, 24.0), "crate": (28.0, 20.0)}

# The sawmill stack's mouth in the sawmill's frame, written as its file's smoke0 node.
SAW_STACK = (19.6, 15.7, -0.4)


def seeded(name):
    return np.random.default_rng(zlib.crc32(("farms:" + name).encode()))


# ---- shared blocks

def align(d):
    """The rotation taking +Y to the unit direction d."""
    d = V(d) / np.linalg.norm(d)
    v = np.cross(UP, d)
    s, c = float(np.linalg.norm(v)), float(np.dot(UP, d))
    if s < 1e-8:
        return np.eye(3) if c > 0 else np.diag([1.0, -1.0, -1.0])
    vx = np.array(((0, -v[2], v[1]), (v[2], 0, -v[0]), (-v[1], v[0], 0)))
    return np.eye(3) + vx + vx @ vx * ((1 - c) / s ** 2)


def log(m, p, q, r, k=None, end=None, n=8, r1=None):
    """A log from p to q, its bark's grain along it (built upright, then laid), its ends ringed."""
    p, q = V(p), V(q)
    c = Mesh()
    A.frustum(c, 0, 0, r, r if r1 is None else r1, 0.0, float(np.linalg.norm(q - p)), n, BA if k is None else k,
              top=LE if end is None else end)
    poly(c, [(r * math.cos(2 * math.pi * i / n), 0.0, r * math.sin(2 * math.pi * i / n)) for i in range(n)],
         LE if end is None else end, -UP)
    return put(m, c, align(q - p), p)


def gaps(m, p, q, out, y0, top, rng, share=0.3, board=0.28, missing=2):
    """Dark slits between a board wall's boards from p to q (feet at y = 0), from y0 up to top (a
    height, or a function of the distance along), and a few boards gone."""
    p, q, out = V(p), V(q), V(out)
    length = float(np.linalg.norm(q - p))
    d, lift = (q - p) / length, out * 0.015

    def h(t):
        return top(t) if callable(top) else top
    t = board
    while t < length - 0.1:
        if rng.uniform() < share and h(t) - y0 > 0.4:
            a = p + d * t + lift
            poly(m, [a + UP * y0, a + d * 0.035 + UP * y0, a + d * 0.035 + UP * h(t), a + UP * h(t)], SH, out)
        t += board
    for _ in range(missing):
        t = rng.uniform(0.4, max(0.5, length - 0.8))
        hi = h(t)
        if hi - y0 < 1.0:
            continue
        ya = rng.uniform(y0, y0 + (hi - y0) * 0.4)
        yb = rng.uniform(ya + 0.5, hi)
        a = p + d * t + lift
        poly(m, [a + UP * ya, a + d * board + UP * ya, a + d * board + UP * yb, a + UP * yb], SH, out)


def stone_window(m, c, out, w, h, trim, shutter=None, panes=(2, 2), lintel=None):
    """A window in a stone wall: the sash in its casing, a flat dressed lintel proud over it, and
    board shutters folded back either side."""
    window(m, c, out, w, h, trim, GL, panes=panes)
    obox(m, V(c), out, -w / 2 - 0.2, w / 2 + 0.2, h / 2 + 0.12, h / 2 + 0.42, 0, 0.07, DR if lintel is None else lintel)
    if shutter is not None:
        for s in (-1, 1):
            a, b = sorted((s * (w / 2 + 0.12), s * (w / 2 + 0.12 + w / 2)))
            obox(m, V(c), out, a, b, -h / 2, h / 2, 0.0, 0.05, shutter)


def quoins(m, hx, hz, y1, k, y0=0.0, course=0.42):
    """Dressed corner stones on the four corners of a block hx by hz, long and short in turn."""
    for cx in (-hx, hx):
        for cz in (-hz, hz):
            sx, sz = np.sign(cx), np.sign(cz)
            j, y = 0, y0
            while y + course * 0.9 < y1:
                lx, lz = (0.75, 0.4) if j % 2 == 0 else (0.4, 0.75)
                x0, x1 = sorted((cx - sx * lx, cx + sx * 0.04))
                z0, z1 = sorted((cz - sz * lz, cz + sz * 0.04))
                box(m, x0, x1, y + 0.02, min(y + course - 0.03, y1), z0, z1, k, top=False)
                y += course
                j += 1


def tails(m, x0, x1, zw, side, eave, over, slope, k=None, every=0.9, t=0.09, eave_at=None):
    """Rafter tails under an eave along X from the wall at zw out over the overhang on side."""
    for x in np.arange(x0 + every / 2, x1, every):
        e = eave if eave_at is None else eave_at(x)
        beam(m, (x, e - 0.04, zw), (x, e - 0.04 - over * slope, zw + side * over), TM if k is None else k, t)


def sag_roof(m, x0, x1, hz, eave, ridge, k, over=0.4, sag=0.0, segs=4, drop=(), zc=0.0, under=None):
    """A gable roof along X whose ridge and eaves sag in the middle by sag, in segs panels a side;
    a panel (i, side) named in drop is gone."""
    s = (ridge - eave) / hz
    xs = np.linspace(x0 - over, x1 + over, segs + 1)
    for i in range(segs):
        xa, xb = xs[i], xs[i + 1]
        for side in (-1, 1):
            if (i, side) in drop:
                continue
            zo = zc + side * (hz + over)
            pts = [(xa, eave_dip(xa, x0, x1, eave, sag) - over * s, zo), (xb, eave_dip(xb, x0, x1, eave, sag) - over * s, zo),
                   (xb, ridge - dip(xb, x0, x1, sag), zc), (xa, ridge - dip(xa, x0, x1, sag), zc)]
            poly(m, pts, k, (0, 1, side * s))
            poly(m, [(p[0], p[1] - 0.1, p[2]) for p in pts], TM if under is None else under, (0, -1, -side * s))


def dip(x, x0, x1, sag):
    return sag * math.sin(math.pi * min(max((x - x0) / (x1 - x0), 0.0), 1.0))


def eave_dip(x, x0, x1, eave, sag):
    return eave - 0.6 * dip(x, x0, x1, sag)


def gable_ends(m, x0, x1, hz, eave, ridge, k, zc=0.0):
    for x, s in ((x0, -1), (x1, 1)):
        poly(m, [(x, eave, zc - hz), (x, eave, zc + hz), (x, ridge, zc)], k, (s, 0, 0))


def far_house(f, hx, hz, eave, ridge, wall, roof, y0=0.0, x=0.0):
    """A far stand-in block with its ridge along X."""
    p = Mesh()
    prism(p, [(-hz, y0), (hz, y0), (hz, eave), (0, ridge), (-hz, eave)], -hx, hx, wall, roof)
    put(f, p, rot(ry=90), (x, 0, 0))


def col_house(hx, hz, eave, ridge, x=0.0, z=0.0, y0=0.0):
    return moved(col_prism([(-hz, y0), (hz, y0), (hz, eave), (0, ridge), (-hz, eave)], -hx, hx), rot(ry=90), (x, 0, z))


def wedge_x(m, x0, x1, z_wall, run, h, top, side=None, bottom=False):
    """An earth ramp along X from x0 to x1: h high at the wall line z_wall, falling to the ground run
    metres out toward -Z."""
    p = Mesh()
    prism(p, [(0, 0), (run, 0), (0, h)], x0, x1, top if side is None else side, top, bottom=bottom)
    return put(m, p, rot(ry=90), (0, 0, z_wall))


def col_wedge(x0, x1, z_wall, run, h):
    return wedge_x(Mesh(), x0, x1, z_wall, run, h, 0, 0, bottom=True)


def barrel(m, cx, cz, r, h, k, lid=None, y=0.0, n=10, hoop=ST):
    A.frustum(m, cx, cz, r * 0.88, r, y, y + h / 2, n, k)
    A.frustum(m, cx, cz, r, r * 0.88, y + h / 2, y + h, n, k, top=k if lid is None else lid)
    for f in (0.2, 0.8):
        rr = r * (0.88 + 0.12 * (1 - abs(f - 0.5) * 2)) + 0.015
        A.frustum(m, cx, cz, rr, rr, y + h * f, y + h * f + 0.05, n, hoop)


def drum(m, cx, cz, k, y=0.0, n=8, tops=None):
    """A 55 gallon drum standing at (cx, cz); tops tears it open."""
    cylinder(m, cx, cz, 0.29, y, y + 0.88, n, k, top=k if tops is None else None, tops=tops, inner=CH if tops else None)
    if tops is None:
        A.frustum(m, cx, cz, 0.302, 0.302, y + 0.42, y + 0.46, n, k)


def jug(m, cx, cz, y=0.0, k=None):
    k = M["crock"] if k is None else k
    A.frustum(m, cx, cz, 0.1, 0.13, y, y + 0.18, 7, k)
    A.frustum(m, cx, cz, 0.13, 0.05, y + 0.18, y + 0.3, 7, k)
    A.frustum(m, cx, cz, 0.04, 0.04, y + 0.3, y + 0.36, 7, k, top=SH)


def wagon_wheel(m, c, r, k=TM):
    """A spoked wheel turning about X: its iron tyre, felloes, spokes and hub."""
    w = Mesh()
    K.spoked(w, (0, 0, 0), r, k, n=12, spokes=8, t=0.07)
    K.wheel(w, (0, 0, 0), r * 0.18, 0.26, k, n=6)
    put(m, w, rot(ry=90), c)


def burnt_timber(md, rect, eave, wk, rk, rng, chimneys=(), piers=None, floor=0.0):
    """A frame building burnt out, as coal_town.burnt_frame: a corner standing, the rest torn low,
    the roof fallen on the rubble, loose boards; each chimney (cx, cz, top, k, half) left whole."""
    x0, x1, z0, z1 = rect
    W = md.wreck
    A.scorch(W, rect, s=1.3)
    if piers is not None:
        for x in (x0 + 0.25, x1 - 0.25):
            for z in (z0 + 0.25, z1 - 0.25):
                box(W, x - 0.25, x + 0.25, 0, max(floor, 0.4), z - 0.25, z + 0.25, piers)
    a = min(3.0, (z1 - z0) * 0.45)
    tall = eave * 0.8
    K.wall_run(W, (x1, 0, z1 - a), (x1, 0, z1), (1, 0, 0), [0.8, 1.6 + rng.uniform(0, 0.6), tall * 0.75, tall], wk, rng, burnt=0.3)
    K.wall_run(W, (x1, 0, z1), (x1 - a, 0, z1), (0, 0, 1), [tall, tall * 0.6, 0.6], wk, rng, burnt=0.3)
    K.low_walls(W, rect, 0.2, 1.0, wk, rng, skip=(1, 2))
    K.wall_run(W, (x1, 0, z0), (x1, 0, z1 - a), (1, 0, 0), rng.uniform(0.2, 1.0, 4).tolist(), wk, rng)
    K.wall_run(W, (x1 - a, 0, z1), (x0, 0, z1), (0, 0, 1), rng.uniform(0.2, 1.0, 4).tolist(), wk, rng)
    for cx, cz, top, k, hw in chimneys:
        box(W, cx - hw, cx + hw, 0, top, cz - hw, cz + hw, k)
        box(md.wreck_far, cx - hw, cx + hw, 0, top, cz - hw, cz + hw, k)
        md.wreck_cols.append(col_box(cx - hw, cx + hw, 0, top, cz - hw, cz + hw))
    A.heap(W, CH, (x0 + x1) / 2 - 0.4, (z0 + z1) / 2, min(x1 - x0, z1 - z0) * 0.32, 1.2, rng)
    fallen_floor(W, rect, rng, hi=min(1.8, eave * 0.5), every=0.8)
    slab(W, rk, (x1 - x0) * 0.55, (z1 - z0) * 0.4, rot(rng.uniform(-8, 8), rng.uniform(-20, 20), 22),
         ((x0 + x1) / 2 - 0.6, 0.9, (z0 + z1) / 2 + 0.4))
    md.debris += scatter(rng, rect, [wk, rk, CH], 6)
    A.far_plate(md, rect, 0.9)
    box(md.wreck_far, x1 - 0.3, x1, 0, tall, z1 - a, z1, wk)
    md.wreck_cols += [col_box(x0, x1, 0, 1.1, z0, z1), col_box(x1 - 0.3, x1, 0, tall, z1 - a, z1)]


def fallen_floor(W, rect, rng, hi=2.0, every=0.6, t=0.2, gone=0.3, k=CH):
    """A burnt floor's or loft's joists fallen across the shell, one end hung up on a sill, some gone."""
    x0, x1, z0, z1 = rect
    for x in np.arange(x0 + 0.3, x1 - 0.2, every):
        if rng.uniform() < gone:
            continue
        a, b = (z0 + 0.3, z1 - 0.3 - rng.uniform(0, 1.5)) if rng.uniform() < 0.5 else (z1 - 0.3, z0 + 0.3 + rng.uniform(0, 1.5))
        j = rng.uniform(-0.15, 0.15)
        beam(W, (x + j, rng.uniform(0.3, hi), a), (x - j, 0.2, b), k, t)


def battens(m, p, q, out, y0, top, k, every=0.6, t=0.06):
    """The battens over a board wall's joints from p to q, from y0 up to top (a height or a function
    of the distance along)."""
    p, q, out = V(p), V(q), V(out)
    length = float(np.linalg.norm(q - p))
    d = (q - p) / length
    for s in np.arange(every / 2, length, every):
        h = top(s) if callable(top) else top
        a = p + d * s + out * (t / 2)
        beam(m, a + UP * y0, a + UP * (h - 0.05), k, t)


def burnt_bits(md, rect, rng, mats, h=0.8, s=1.25, heaps=1, debris=4):
    """A prop's burnt ground, a char heap or two, a few loose pieces, and its far plate and hull."""
    W = md.wreck
    A.scorch(W, rect, s=s)
    x0, x1, z0, z1 = rect
    for i in range(heaps):
        A.heap(W, CH, x0 + (x1 - x0) * (i + 0.5) / heaps + rng.uniform(-0.3, 0.3), (z0 + z1) / 2,
               min(x1 - x0, z1 - z0) * 0.35, h, rng)
    md.debris += scatter(rng, rect, mats, debris, big=0.6)
    A.far_plate(md, rect, h * 0.6)
    md.wreck_cols.append(col_box(x0, x1, 0, h, z0, z1))


def stick(W, rng, p, length, k=CH, t=0.22, up=(0.2, 1.4)):
    """A burnt timber fallen at p, one end propped up."""
    a = rng.uniform(0, 2 * math.pi)
    q = V(p) + V((math.cos(a) * length, 0, math.sin(a) * length))
    beam(W, (p[0], rng.uniform(*up), p[2]), (q[0], 0.1, q[2]), k, t)


# ---- the farm

FARM_PAINTS = {
    "farmhouse": dict(wall="fieldstone", roof="slate", trim="trim_white", leaf="door_green", shutter="door_green",
                      ell="clap_white", porch="tin"),
    "farmhouse_2": dict(wall="tanstone", roof="tin_brown", trim="batten_buff", leaf="trim_brown", shutter="oxide",
                        ell="batten_grey", porch="tin_brown"),
}


def farmhouse(name="farmhouse"):
    """A two-storey fieldstone farmhouse 12 m by 8 m, five bays, the ridge along its width under a
    boxed cornice, a chimney inside each gable, dressed quoins and lintels, shutters, a porch over
    the middle three bays, and a frame kitchen ell behind with its own chimney."""
    rng = seeded(name)
    P = {k: M[v] for k, v in FARM_PAINTS[name].items()}
    wall, trim = P["wall"], P["trim"]
    md = Model()
    n = md.near
    hx, hz, E, R, F = 6.0, 4.0, 6.2, 9.6, 0.45
    slope = (R - E) / hz
    box(n, -hx, hx, 0, E, -hz, hz, wall, top=False)
    A.ridge_roof(n, -hx, hx, hz, E, R, P["roof"], over=0.3, ends=wall)
    quoins(n, hx, hz, E, DR)
    for s in (-1, 1):
        z0, z1 = sorted((s * hz, s * (hz + 0.26)))
        box(n, -hx - 0.3, hx + 0.3, E - 0.55, E - 0.3, z0, z1, trim, bottom=True)
        for z in (-hz - 0.3, hz + 0.3):
            beam(n, (s * (hx + 0.32), E - 0.3 * slope, z), (s * (hx + 0.32), R + 0.02, 0.0), trim, 0.1)
        cx = s * (hx - 0.75)
        box(n, cx - 0.45, cx + 0.45, R - 1.2, R + 1.3, -0.55, 0.55, wall, top=False)
        box(n, cx - 0.55, cx + 0.55, R + 1.3, R + 1.45, -0.65, 0.65, DR)
        poly(n, [(cx - 0.3, R + 1.46, -0.4), (cx + 0.3, R + 1.46, -0.4), (cx + 0.3, R + 1.46, 0.4), (cx - 0.3, R + 1.46, 0.4)], SH, UP)
    g1, g2 = F + 1.35, F + 4.05
    bays = (-4.5, -2.25, 0.0, 2.25, 4.5)
    for x in bays:
        if x != 0.0:
            stone_window(n, (x, g1, hz), (0, 0, 1), 0.95, 1.6, trim, P["shutter"])
        stone_window(n, (x, g2, hz), (0, 0, 1), 0.95, 1.5, trim, P["shutter"])
    door(n, (0, F, hz), (0, 0, 1), 1.1, 2.15, P["leaf"], trim)
    window(n, (0, F + 2.45, hz), (0, 0, 1), 1.1, 0.32, trim, GL, panes=(3, 1))
    obox(n, V((0, F + 2.45, hz)), (0, 0, 1), -0.8, 0.8, 0.3, 0.6, 0, 0.07, DR)
    for x in (-4.5, -1.5):
        stone_window(n, (x, g1, -hz), (0, 0, -1), 0.95, 1.6, trim)
    for x in (-4.5, -1.5, 1.5, 4.5):
        stone_window(n, (x, g2, -hz), (0, 0, -1), 0.95, 1.5, trim)
    for s in (-1, 1):
        stone_window(n, (s * hx, g1, 1.7), (s, 0, 0), 0.95, 1.6, trim, P["shutter"])
        stone_window(n, (s * hx, g2, 1.7), (s, 0, 0), 0.95, 1.5, trim)
        window(n, (s * hx, E + 1.1, -1.4), (s, 0, 0), 0.6, 0.75, trim, GL, panes=(1, 1))
    # The porch: a stone base, a board deck, four posts, a tin shed roof on exposed rafters, steps.
    px0, px1, pz = -3.5, 3.5, hz + 2.4
    box(n, px0, px1, 0, 0.3, hz, pz, wall, top=False)
    box(n, px0, px1, 0.3, F, hz, pz, TM)
    for x in (px0 + 0.15, -1.15, 1.15, px1 - 0.15):
        box(n, x - 0.09, x + 0.09, F, 3.05, pz - 0.29, pz - 0.11, trim)
        box(n, x - 0.14, x + 0.14, F, F + 0.25, pz - 0.34, pz - 0.06, trim)
    box(n, px0 - 0.05, px1 + 0.05, 3.05, 3.25, pz - 0.32, pz - 0.08, trim, bottom=True)
    roof = [(px0 - 0.2, 3.62, hz), (px1 + 0.2, 3.62, hz), (px1 + 0.2, 3.18, pz + 0.3), (px0 - 0.2, 3.18, pz + 0.3)]
    poly(n, roof, P["porch"], (0, 1, 0.18))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in roof], TM, (0, -1, -0.18))
    for x in np.linspace(px0, px1, 8):
        beam(n, (x, 3.5, hz), (x, 3.08, pz + 0.28), TM, 0.08)
    stairs(n, (0, 0, pz), (0, 0, 1), 1.8, F, 2, DR)
    railing(n, (px0 + 0.15, F, pz - 0.2), (-1.15, F, pz - 0.2), 0.8, trim, gap=0.4)
    railing(n, (1.15, F, pz - 0.2), (px1 - 0.15, F, pz - 0.2), 0.8, trim, gap=0.4)
    # The kitchen ell: frame, a storey and a half, its ridge along Z, a brick chimney at its end.
    ex0, ex1, ez = 0.8, 5.8, -hz - 4.6
    ecx, EE, ER = (ex0 + ex1) / 2, 3.3, 5.5
    ell = P["ell"]
    box(n, ex0, ex1, 0, EE, ez, -hz, ell, top=False)
    r = Mesh()
    gable_roof(r, (ex1 - ex0) / 2, EE, ER, ez, -hz + 0.6, P["roof"], over=0.3)
    put(n, r, None, (ecx, 0, 0))
    poly(n, [(ex0, EE, ez), (ex1, EE, ez), (ecx, ER, ez)], ell, (0, 0, -1))
    box(n, ecx - 0.4, ecx + 0.4, 3.0, ER + 1.0, ez + 0.4, ez + 1.2, BRK)
    door(n, (ex1, 0.25, ez + 1.4), (1, 0, 0), 0.9, 2.0, P["leaf"], trim)
    stairs(n, (ex1, 0, ez + 1.4), (1, 0, 0), 1.0, 0.25, 1, DR)
    window(n, (ex1, 1.7, ez + 3.2), (1, 0, 0), 0.8, 1.25, trim, GL)
    window(n, (ex0, 1.7, ez + 2.3), (-1, 0, 0), 0.8, 1.25, trim, GL)
    window(n, (ecx + 1.2, 1.7, ez), (0, 0, -1), 0.8, 1.25, trim, GL)
    for z in np.arange(ez + 0.35, -hz, 0.7):
        for s in (-1, 1):
            beam(n, (ecx + s * 2.5, EE - 0.03, z), (ecx + s * 2.78, EE - 0.25, z), TM, 0.08)
    # A cellar window low on the front, the downspouts.
    window(n, (-4.5, 0.25, hz), (0, 0, 1), 0.8, 0.3, trim, SH, panes=(3, 1))
    for s in (-1, 1):
        beam(n, (s * (hx - 0.15), 0.1, hz + 0.32), (s * (hx - 0.15), E - 0.4, hz + 0.32), ST, 0.08)
    f = md.far
    far_house(f, hx, hz, E, R, wall, P["roof"])
    box(f, px0, px1, 0, 3.2, hz, pz, wall, top=False)
    poly(f, [(px0, 3.2, hz), (px1, 3.2, hz), (px1, 3.2, pz), (px0, 3.2, pz)], P["porch"], UP)
    box(f, ex0, ex1, 0, EE, ez, -hz, ell, top=False)
    p = Mesh()
    prism(p, [(ex0 - ecx, 0), (ex1 - ecx, 0), (ex1 - ecx, EE), (0, ER), (ex0 - ecx, EE)], ez, -hz, ell, P["roof"])
    put(f, p, None, (ecx, 0, 0))
    for s in (-1, 1):
        box(f, s * (hx - 0.75) - 0.45, s * (hx - 0.75) + 0.45, R - 0.8, R + 1.4, -0.55, 0.55, wall)
    md.cols += [col_house(hx, hz, E, R), col_box(px0, px1, 0, 3.6, hz, pz + 0.3), col_box(ex0, ex1, 0, ER, ez, -hz),
                col_box(-hx + 0.3, -hx + 1.2, R - 1.2, R + 1.45, -0.55, 0.55), col_box(hx - 1.2, hx - 0.3, R - 1.2, R + 1.45, -0.55, 0.55)]
    # The wreck: the stone shell stands broken, both chimneys whole, the ell and porch burnt to the sills.
    A.burnt_masonry(md, (-hx, hx, -hz, hz), E, wall, P["roof"], rng, far_h=3.4)
    W = md.wreck
    for s in (-1, 1):
        cx = s * (hx - 0.75)
        box(W, cx - 0.45, cx + 0.45, 0, R + 1.3, -0.55, 0.55, wall)
        box(md.wreck_far, cx - 0.45, cx + 0.45, 0, R + 1.3, -0.55, 0.55, wall)
        md.wreck_cols.append(col_box(cx - 0.45, cx + 0.45, 0, R + 1.3, -0.55, 0.55))
    K.low_walls(W, (ex0, ex1, ez, -hz), 0.2, 0.9, ell, rng, skip=(2,))
    A.heap(W, CH, ecx, ez + 2.2, 1.7, 1.0, rng)
    box(W, ecx - 0.4, ecx + 0.4, 0, 2.2, ez + 0.4, ez + 1.2, BRK)
    box(W, px0, px1, 0, 0.3, hz, pz, wall, top=True)
    # Two floors' joists down inside the shell, and the roof's rafters fallen on them.
    fallen_floor(W, (-hx + 0.4, hx - 0.4, -hz + 0.4, hz - 0.4), rng, hi=3.2, every=0.55, t=0.22)
    fallen_floor(W, (-hx + 0.6, hx - 0.6, -hz + 0.6, hz - 0.6), rng, hi=1.6, every=0.9, t=0.18, gone=0.5)
    for i in range(3):
        stick(W, rng, (rng.uniform(px0, px1), 0, pz - 0.3), 2.6, t=0.14)
    return md


def bank_barn():
    """A Pennsylvania bank barn levelled for a yard: a fieldstone stable storey 28 m by 12 m with
    stone gables to the eaves, a timber upper storey of faded red vertical boards over a 2.4 m forebay
    toward the yard (+Z), a slate roof on rafter tails with two ventilators, and a built-up earth
    ramp between stone wing walls to the two pairs of wagon doors on the bank side (-Z)."""
    rng = seeded("bank_barn")
    md = Model()
    n = md.near
    L, D, Fb, B, E = 14.0, 6.0, 2.4, 3.2, 8.2
    zc, hz = Fb / 2, D + Fb / 2
    R = E + 0.8 * hz
    slope = (R - E) / hz
    RED, WHT = M["barn_red"], M["trim_white"]
    box(n, -L, L, 0, B, -D, D, FS, top=False)
    quoins(n, L, D, B, DR)
    face_on(n, (0, 0, D), (0, 0, 1), -L + 0.02, L - 0.02, 0.02, B - 0.02, M["limewash"], lift=0.012)
    for s in (-1, 1):
        poly(n, [(s * L, B, -D), (s * L, B, D), (s * L, E, D), (s * L, E, -D)], FS, (s, 0, 0))
        poly(n, [(s * L, B, D), (s * L, B, D + Fb), (s * L, E, D + Fb), (s * L, E, D)], RED, (s, 0, 0))
        for z in (-3.5, 0.0, 3.5):
            face_on(n, (s * L, 4.6, z), (s, 0, 0), -0.07, 0.07, 0.0, 1.3, SH, lift=0.015)
        window(n, (s * L, E + 2.7, zc), (s, 0, 0), 1.1, 1.7, WHT, SH, panes=(1, 5))
        window(n, (s * L, 1.7, -2.0), (s, 0, 0), 0.7, 0.6, WHT, GL, panes=(2, 1))
    poly(n, [(-L, B, -D), (L, B, -D), (L, E, -D), (-L, E, -D)], RED, (0, 0, -1))
    poly(n, [(-L, B, D + Fb), (L, B, D + Fb), (L, E, D + Fb), (-L, E, D + Fb)], RED, (0, 0, 1))
    poly(n, [(-L, B, D), (L, B, D), (L, B, D + Fb), (-L, B, D + Fb)], TM, -UP)
    A.ridge_roof(n, -L, L, hz, E, R, M["slate"], over=0.5, ends=RED, zc=zc)
    for s in (-1, 1):
        tails(n, -L, L, zc + s * hz, s, E, 0.5, slope, every=1.15)
        z0, z1 = sorted((zc + s * (hz + 0.46), zc + s * (hz + 0.5)))
        box(n, -L - 0.5, L + 0.5, E - 0.5 * slope - 0.32, E - 0.5 * slope - 0.12, z0, z1, WHT)
    # Board gaps and missing boards on the timber walls and gables.
    gaps(n, (-L, 0, -D), (L, 0, -D), (0, 0, -1), B + 0.1, E - 0.1, rng)
    gaps(n, (L, 0, D + Fb), (-L, 0, D + Fb), (0, 0, 1), B + 0.1, E - 0.1, rng, missing=3)
    for s in (-1, 1):
        gaps(n, (s * L, 0, zc - hz * s), (s * L, 0, zc + hz * s), (s, 0, 0), E + 0.1,
             lambda t: E + (R - E) * (1 - abs(t - hz) / hz) - 0.2, rng, share=0.25, missing=1)
    # The forebay's joist ends, its windows and hay door; the stable doors under it.
    for x in np.arange(-L + 0.5, L, 1.2):
        box(n, x - 0.1, x + 0.1, B - 0.28, B, D, D + Fb + 0.06, TM, bottom=True)
    for x in (-10.5, -6.0, 6.0, 10.5):
        window(n, (x, B + 2.2, D + Fb), (0, 0, 1), 0.8, 0.8, WHT, GL, panes=(2, 2))
    door(n, (0, B + 1.6, D + Fb), (0, 0, 1), 2.2, 2.4, RED, WHT)
    for x in (-11.0, -5.5, 0.0, 5.5, 11.0):
        door(n, (x, 0, D), (0, 0, 1), 1.2, 2.1, M["batten_grey"], WHT)
        obox(n, V((x, 0, D)), (0, 0, 1), -0.8, 0.8, 2.15, 2.4, 0, 0.12, TM)
        beam(n, (x - 0.55, 1.05, D + 0.04), (x + 0.55, 1.05, D + 0.04), WHT, 0.06)
    for x in (-8.25, -2.75, 2.75, 8.25):
        window(n, (x, 1.7, D), (0, 0, 1), 0.75, 0.65, WHT, GL, panes=(2, 1))
    # The wagon doors over the ramp, each pair with its white Z braces.
    for x in (-6.0, 6.0):
        door(n, (x, B, -D), (0, 0, -1), 4.4, 4.0, RED, WHT)
        for a in (x - 2.1, x + 0.05):
            b = a + 2.05
            z = -D - 0.06
            beam(n, (a, B + 0.25, z), (b, B + 0.25, z), WHT, 0.12)
            beam(n, (a, B + 3.8, z), (b, B + 3.8, z), WHT, 0.12)
            beam(n, (a, B + 0.25, z), (b, B + 3.8, z), WHT, 0.1)
    # Two ventilators on the ridge, a hay hood over the gable's hay door.
    for x in (-6.5, 6.5):
        box(n, x - 0.7, x + 0.7, R - 0.6, R + 1.0, zc - 0.7, zc + 0.7, WHT, top=False)
        for s in (-1, 1):
            window(n, (x, R + 0.35, zc + s * 0.7), (0, 0, s), 0.9, 0.7, WHT, SH, panes=(1, 3))
        for i, (a, b) in enumerate((((-0.95, -0.95), (0.95, -0.95)), ((0.95, -0.95), (0.95, 0.95)),
                                    ((0.95, 0.95), (-0.95, 0.95)), ((-0.95, 0.95), (-0.95, -0.95)))):
            poly(n, [(x + a[0], R + 1.0, zc + a[1]), (x + b[0], R + 1.0, zc + b[1]), (x, R + 1.9, zc)], M["slate"],
                 ((a[0] + b[0]) / 2, 0.8, (a[1] + b[1]) / 2))
        beam(n, (x, R + 1.9, zc), (x, R + 2.6, zc), ST, 0.05)
    # The ramp: earth built up to the upper floor, stone wing walls, a timber sill at the doors.
    run = 11.0
    wedge_x(n, -9.5, 9.5, -D, run, B, EA, side=M["sod"])
    for s in (-1, 1):
        xs, xi = s * 9.5, s * 9.0
        poly(n, [(xs, 0, -D), (xs, 0, -D - run), (xs, 0.35, -D - run), (xs, B + 0.4, -D)], FS, (s, 0, 0))
        poly(n, [(xi, 0.35, -D - run), (xs, 0.35, -D - run), (xs, B + 0.4, -D), (xi, B + 0.4, -D)], DR, (0, 1, -0.3))
        poly(n, [(xi, 0.0, -D - run), (xi, 0.35, -D - run), (xi, B + 0.4, -D), (xi, B, -D)], FS, (-s, 0, 0))
        poly(n, [(xi, 0, -D - run), (xs, 0, -D - run), (xs, 0.35, -D - run), (xi, 0.35, -D - run)], FS, (0, 0, -1))
    box(n, -9.0, 9.0, B - 0.05, B + 0.08, -D - 0.5, -D, TM)
    f = md.far
    box(f, -L, L, 0, B, -D, D, FS, top=False)
    box(f, -L, L, B, E, -D, D + Fb, RED, top=False)
    p = Mesh()
    prism(p, [(-hz, E), (hz, E), (0, R)], -L, L, RED, M["slate"], bottom=False)
    put(f, p, rot(ry=90), (0, 0, zc))
    wedge_x(f, -9.5, 9.5, -D, run, B, EA, side=FS)
    md.cols += [col_box(-L, L, 0, B, -D, D), col_box(-L, L, B, E, -D, D + Fb), col_house(L, hz, E, R, z=zc, y0=E - 0.01),
                col_wedge(-9.5, 9.5, -D, run, B + 0.3)]
    # The wreck: the stone storey and gables broken down, the timber gone, charred beams across the
    # shell and the forebay's joists fallen in front; the ramp stands.
    A.burnt_masonry(md, (-L, L, -D, D), 5.6, FS, M["slate"], rng, far_h=3.0)
    W = md.wreck
    wedge_x(W, -9.5, 9.5, -D, run, B, EA, side=M["sod"])
    for s in (-1, 1):
        box(W, s * 9.5 - 0.25, s * 9.5 + 0.25, 0, 1.6, -D - run * 0.55, -D, FS)
    for i in range(9):
        x = -L + 1.5 + i * 3.2 + rng.uniform(-0.6, 0.6)
        beam(W, (x, rng.uniform(1.2, 3.0), rng.uniform(-D + 0.5, D - 0.5)), (x + rng.uniform(-2.5, 2.5), 0.25, rng.uniform(-D + 0.5, D - 0.5)), CH, 0.3)
    for i in range(5):
        x = rng.uniform(-L + 1, L - 1)
        beam(W, (x, rng.uniform(0.3, 1.2), D - 0.4), (x + rng.uniform(-1.5, 1.5), 0.1, D + Fb + rng.uniform(0.5, 1.5)), CH, 0.25)
    for x, z in ((-7.0, -2.0), (1.5, 2.5), (8.5, -1.0)):
        beam(W, (x, 0, z), (x + 0.2, rng.uniform(4.0, 6.0), z), CH, 0.32)
    # The barn floor's joists fallen into the stable storey.
    fallen_floor(W, (-L + 0.5, L - 0.5, -D + 0.5, D - 0.5), rng, hi=2.8, every=0.7, t=0.26)
    wedge_x(md.wreck_far, -9.5, 9.5, -D, run, B, EA, side=FS)
    md.wreck_cols.append(col_wedge(-9.5, 9.5, -D, run, B))
    return md


def springhouse():
    """A fieldstone springhouse 4 m by 3.4 m over its spring, gable to the front under wood
    shingles, a plank door, a slatted vent, and the stone runnel carrying the overflow away."""
    rng = seeded("springhouse")
    md = Model()
    n = md.near
    hx, hz, E, R = 2.0, 1.7, 2.5, 4.0
    SHG = M["shingle"]
    box(n, -hx, hx, 0, E, -hz, hz, FS, top=False)
    gable_roof(n, hx, E, R, -hz, hz, SHG, over=0.3)
    for s in (-1, 1):
        poly(n, [(-hx, E, s * hz), (hx, E, s * hz), (0, R, s * hz)], FS, (0, 0, s))
        for z in np.arange(-hz - 0.1, hz + 0.3, 0.6):
            beam(n, (s * hx, E - 0.03, z), (s * (hx + 0.28), E - 0.03 - 0.28 * (R - E) / hx, z), TM, 0.08)
    quoins(n, hx, hz, E, DR, course=0.36)
    door(n, (0, 0.15, hz), (0, 0, 1), 0.9, 1.85, TM, DR)
    box(n, -0.7, 0.7, 0, 0.15, hz, hz + 0.5, DR)
    obox(n, V((0, 0.15, hz)), (0, 0, 1), -0.75, 0.75, 1.9, 2.2, 0, 0.08, DR)
    window(n, (hx, 1.5, 0), (1, 0, 0), 0.6, 0.45, TM, SH, panes=(1, 3))
    window(n, (0, 3.1, hz), (0, 0, 1), 0.4, 0.35, TM, SH, panes=(1, 2))
    # The runnel: a stone channel out of the -X wall with the water in it.
    A.tub(n, -hx - 3.4, -hx, 0, 0.32, 0.2, 0.95, DR, t=0.12, floor=0.12)
    poly(n, [(-hx - 3.28, 0.2, 0.32), (-hx, 0.2, 0.32), (-hx, 0.2, 0.83), (-hx - 3.28, 0.2, 0.83)], M["water"], UP)
    A.heap(n, M["stone"], -hx - 3.9, 0.6, 0.6, 0.35, rng)
    f = md.far
    prism(f, [(-hx, 0), (hx, 0), (hx, E), (0, R), (-hx, E)], -hz, hz, FS, SHG)
    box(f, -hx - 3.4, -hx, 0, 0.32, 0.2, 0.95, DR)
    md.cols += [col_prism([(-hx, 0), (hx, 0), (hx, E), (0, R), (-hx, E)], -hz, hz), col_box(-hx - 3.4, -hx, 0, 0.32, 0.2, 0.95)]
    A.burnt_masonry(md, (-hx, hx, -hz, hz), E, FS, SHG, rng, far_h=1.3)
    A.tub(md.wreck, -hx - 3.4, -hx, 0, 0.32, 0.2, 0.95, DR, t=0.12, floor=0.12)
    return md


def corn_crib():
    """A slatted corn crib 6.4 m long on stone piers, its walls flaring outward to the eaves, the
    ears showing gold between the slats, board gable ends with a door, a tin roof."""
    rng = seeded("corn_crib")
    md = Model()
    n = md.near
    L, y0, E, w0, w1 = 3.2, 0.9, 3.8, 0.8, 1.25
    R = E + 0.95
    CORN = M["corn"]

    def zw(y):
        return w0 + (w1 - w0) * (y - y0) / (E - y0)
    for x in (-L + 0.3, 0.0, L - 0.3):
        for s in (-1, 1):
            box(n, x - 0.22, x + 0.22, 0, y0 - 0.15, s * w0 - 0.22, s * w0 + 0.22, FS)
    box(n, -L - 0.1, L + 0.1, y0 - 0.15, y0, -w0 - 0.12, w0 + 0.12, TM, bottom=True)
    for s in (-1, 1):
        a, b = zw(y0) - 0.08, zw(E - 0.55) - 0.08
        poly(n, [(-L + 0.1, y0, s * a), (L - 0.1, y0, s * a), (L - 0.1, E - 0.55, s * b), (-L + 0.1, E - 0.55, s * b)], CORN, (0, 0.1, s))
        for y in np.arange(y0 + 0.08, E - 0.05, 0.2):
            beam(n, (-L, y, s * (zw(y) + 0.05)), (L, y, s * (zw(y) + 0.05)), TM, 0.07)
        for x in (-L, 0.0, L):
            beam(n, (x, y0, s * (w0 + 0.12)), (x, E, s * (w1 + 0.12)), TM, 0.16)
    poly(n, [(-L + 0.1, E - 0.55, -w1 + 0.15), (L - 0.1, E - 0.55, -w1 + 0.15), (L - 0.1, E - 0.55, w1 - 0.15), (-L + 0.1, E - 0.55, w1 - 0.15)], CORN, UP)
    for x, s in ((-L - 0.05, -1), (L + 0.05, 1)):
        poly(n, [(x, y0, -w0 - 0.1), (x, y0, w0 + 0.1), (x, E, w1 + 0.1), (x, E, -w1 - 0.1)], GREY, (s, 0, 0))
        poly(n, [(x, E, -w1 - 0.1), (x, E, w1 + 0.1), (x, R, 0)], GREY, (s, 0, 0))
    door(n, (L + 0.05, y0 + 0.4, 0), (1, 0, 0), 0.9, 1.6, GREY, TM)
    gaps(n, (-L - 0.05, 0, w1), (-L - 0.05, 0, -w1), (-1, 0, 0), y0 + 0.1, E - 0.1, rng, share=0.35, missing=1)
    A.ridge_roof(n, -L - 0.05, L + 0.05, w1 + 0.1, E, R, TIN, over=0.35)
    tails(n, -L, L, w1 + 0.1, 1, E, 0.35, (R - E) / (w1 + 0.1), every=0.8, t=0.07)
    tails(n, -L, L, -w1 - 0.1, -1, E, 0.35, (R - E) / (w1 + 0.1), every=0.8, t=0.07)
    f = md.far
    p = Mesh()
    # Vertical sides, so prism gives them the corn and the slopes the tin.
    prism(p, [(-w1, 0), (w1, 0), (w1, E), (0, R), (-w1, E)], -L, L, CORN, TIN, end=GREY)
    put(f, p, rot(ry=90))
    md.cols.append(moved(col_prism([(-w0, 0), (w0, 0), (w1, E), (0, R), (-w1, E)], -L, L), rot(ry=90)))
    rect = (-L, L, -w1, w1)
    W = md.wreck
    A.scorch(W, rect, s=1.6)
    for x in (-L + 0.3, 0.0, L - 0.3):
        for s in (-1, 1):
            box(W, x - 0.22, x + 0.22, 0, y0 - 0.15, s * w0 - 0.22, s * w0 + 0.22, FS)
    A.heap(W, CH, -1.2, 0.0, 1.6, 1.4, rng)
    A.heap(W, CORN, 1.4, 0.1, 1.3, 1.0, rng)
    A.heap(W, CH, 1.6, -0.4, 1.0, 1.2, rng)
    for i in range(6):
        beam(W, (rng.uniform(-L, L), rng.uniform(0.6, 2.2), rng.uniform(-1.0, 1.0)), (rng.uniform(-L, L), 0.1, rng.uniform(-2.2, 2.2)), CH, 0.12)
    slab(W, TIN, 2.8, 1.4, rot(rng.uniform(-10, 10), 15, 18), (0.4, 1.1, 0.3))
    md.debris += scatter(rng, rect, [TM, CH, TIN], 4, big=0.6)
    A.far_plate(md, rect, 1.2)
    md.wreck_cols.append(col_box(-L, L, 0, 1.4, -w1, w1))
    return md


def silo():
    """A wooden stave silo 4.8 m across and 12.5 m tall on a concrete ring, steel hoops every metre,
    a tin cone roof with a vent, and the boarded chute with its ladder up the yard side."""
    rng = seeded("silo")
    md = Model()
    n = md.near
    r, H = 2.4, 12.5
    SV = M["staves"]
    cylinder(n, 0, 0, r + 0.15, 0, 0.5, 16, M["concrete"], top=M["concrete"])
    cylinder(n, 0, 0, r, 0.5, H, 16, SV)
    for y in np.arange(1.3, H - 0.4, 1.1):
        A.frustum(n, 0, 0, r + 0.035, r + 0.035, y, y + 0.07, 16, ST)
    cylinder(n, 0, 0, r + 0.3, H, H + 0.12, 16, TIN, top=TIN, cone=1.7)
    cylinder(n, 0, 0, 0.35, H + 1.6, H + 2.1, 8, TIN, top=TIN, cone=0.35)
    box(n, -0.5, 0.5, 0.5, H + 0.4, r - 0.15, r + 0.6, GREY, top=True)
    for y in np.arange(1.0, H, 1.0):
        beam(n, (-0.32, y, r + 0.64), (0.32, y, r + 0.64), TM, 0.06)
    for x in (-0.36, 0.36):
        beam(n, (x, 0.5, r + 0.66), (x, H, r + 0.66), TM, 0.08)
    f = md.far
    cylinder(f, 0, 0, r, 0, H, 8, SV, top=TIN, cone=1.7, phase=22.5)
    box(f, -0.5, 0.5, 0.5, H, r - 0.1, r + 0.6, GREY, top=True)
    md.cols += [col_cyl(0, 0, r + 0.3, 0, H + 1.7, n=8), col_box(-0.5, 0.5, 0.5, H + 0.4, r - 0.1, r + 0.65)]
    W = md.wreck
    A.scorch(W, (-r, r, -r, r), s=1.9)
    cylinder(W, 0, 0, r + 0.15, 0, 0.5, 16, M["concrete"], top=M["concrete"])
    tops = [0.5 + rng.uniform(1.5, 5.5) for _ in range(16)]
    cylinder(W, 0, 0, r, 0.5, max(tops), 16, CH, tops=tops, inner=CH)
    for i in range(16):
        if i % 3 == 0:
            j = (i + 1) % 16
            a = 2 * math.pi * (i + 0.5) / 16
            face_on(W, (r * math.cos(a), 0.5, r * math.sin(a)), (math.cos(a), 0, math.sin(a)), -0.4, 0.4, 0.0, min(tops[i], tops[j]) - 0.6, SV, lift=0.01)
    A.heap(W, CH, 0.0, 0.0, 1.8, 2.8, rng, y=0.5)
    cone = Mesh()
    cylinder(cone, 0, 0, r + 0.3, 0, 0.12, 12, TIN, top=TIN, cone=1.7)
    put(W, A.lay(cone, rot(rx=rng.uniform(25, 35), ry=40), (3.6, 0, -2.2), sink=0.25))
    for i in range(10):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(r + 0.6, r + 3.5)
        W.faces += A.lay(K.plank(SV if i % 3 else CH, rng.uniform(2.5, 5.5), 0.22, 0.08, np.eye(3), (0, 0, 0)),
                         rot(rng.uniform(-10, 10), math.degrees(a) + rng.uniform(-30, 30), rng.uniform(-12, 12)),
                         (d * math.cos(a), 0, d * math.sin(a)), sink=0.0).faces
    for i in range(3):
        A.frustum(W, rng.uniform(-1.5, 1.5) + 3.0, rng.uniform(-1.0, 3.0), r + 0.03, r + 0.03, 0.02, 0.08, 12, ST)
    md.debris += scatter(rng, (-r, r, -r, r), [SV, CH], 4, big=0.8)
    F = md.wreck_far
    A.scorch(F, (-r, r, -r, r), s=1.9, n=8)
    cylinder(F, 0, 0, r, 0, 4.0, 6, CH, top=CH)
    md.wreck_cols.append(col_cyl(0, 0, r, 0, 4.5, n=8))
    return md


def chicken_house():
    """A whitewashed board chicken house 9 m by 4.4 m on stone piers, its shed roof of tar paper high
    to the south over a row of windows, a hen door with its cleated ramp, a door at the end."""
    rng = seeded("chicken_house")
    md = Model()
    n = md.near
    hx, hz, y0, Ef, Eb = 4.5, 2.2, 0.35, 3.0, 2.2
    WALL, TP = M["clap_white"], M["tarpaper"]
    s = (Ef - Eb) / (2 * hz)
    for x in (-hx + 0.2, 0.0, hx - 0.2):
        for z in (-hz + 0.2, hz - 0.2):
            box(n, x - 0.2, x + 0.2, 0, y0, z - 0.2, z + 0.2, FS)
    poly(n, [(-hx, y0, hz), (hx, y0, hz), (hx, Ef, hz), (-hx, Ef, hz)], WALL, (0, 0, 1))
    poly(n, [(-hx, y0, -hz), (hx, y0, -hz), (hx, Eb, -hz), (-hx, Eb, -hz)], WALL, (0, 0, -1))
    for x, sx in ((-hx, -1), (hx, 1)):
        poly(n, [(x, y0, -hz), (x, y0, hz), (x, Ef, hz), (x, Eb, -hz)], WALL, (sx, 0, 0))
    roof = [(-hx - 0.3, Eb - 0.35 * s, -hz - 0.35), (hx + 0.3, Eb - 0.35 * s, -hz - 0.35), (hx + 0.3, Ef + 0.45 * s, hz + 0.45), (-hx - 0.3, Ef + 0.45 * s, hz + 0.45)]
    poly(n, roof, TP, (0, 1, -s))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in roof], TM, (0, -1, s))
    box(n, -hx - 0.3, hx + 0.3, Ef - 0.04, Ef + 0.2, hz + 0.42, hz + 0.47, TM)
    for x in np.arange(-hx, hx + 0.1, 0.75):
        beam(n, (x, Ef - 0.02, hz), (x, Ef + 0.4 * s - 0.03, hz + 0.43), TM, 0.07)
    for x in (-3.4, -1.7, 0.0, 1.7, 3.4):
        window(n, (x, 1.75, hz), (0, 0, 1), 1.0, 0.8, M["trim_white"], GL, panes=(3, 2))
    door(n, (2.6, y0, hz), (0, 0, 1), 0.4, 0.45, TM, M["trim_white"])
    p = Mesh()
    box(p, -0.18, 0.18, 0, 0.04, 0, 1.1, TM, bottom=True)
    for i in range(4):
        box(p, -0.18, 0.18, 0.04, 0.07, 0.2 + i * 0.25, 0.24 + i * 0.25, TM)
    put(n, p, rot(rx=-18), (2.6, 0.0, hz))
    door(n, (hx, y0, -0.4), (1, 0, 0), 0.8, 1.9, TM, M["trim_white"])
    window(n, (-hx, 1.5, 0.0), (-1, 0, 0), 0.6, 0.5, M["trim_white"], SH, panes=(1, 2))
    gaps(n, (-hx, 0, -hz), (hx, 0, -hz), (0, 0, -1), y0 + 0.1, Eb - 0.1, rng, share=0.1, missing=2)
    f = md.far
    box(f, -hx, hx, 0, Eb, -hz, hz, WALL, top=False)
    poly(f, [(-hx, Eb, hz), (hx, Eb, hz), (hx, Ef, hz), (-hx, Ef, hz)], WALL, (0, 0, 1))
    poly(f, [(-hx, Eb, -hz), (hx, Eb, -hz), (hx, Ef, hz), (-hx, Ef, hz)], TP, (0, 1, -s))
    md.cols.append(col_box(-hx, hx, 0, Ef + 0.2, -hz, hz))
    burnt_timber(md, (-hx, hx, -hz, hz), Eb, WALL, TP, rng, piers=FS, floor=y0)
    return md


def wagon_shed():
    """An open-fronted wagon shed 10.4 m by 5.6 m, grey boards on three sides, a tin shed roof on
    rafter tails; the hay wagon pulled half out with its load, its spoked wheels, tongue and
    doubletree, and a harness hung on the end wall."""
    rng = seeded("wagon_shed")
    md = Model()
    n = md.near
    hx, hz, Ef, Eb = 5.2, 2.8, 3.8, 3.0
    s = (Ef - Eb) / (2 * hz)
    poly(n, [(-hx, 0, -hz), (hx, 0, -hz), (hx, Eb, -hz), (-hx, Eb, -hz)], GREY, (0, 0, -1))
    poly(n, [(-hx + 0.1, 0, -hz + 0.05), (hx - 0.1, 0, -hz + 0.05), (hx - 0.1, Eb, -hz + 0.05), (-hx + 0.1, Eb, -hz + 0.05)], TM, (0, 0, 1))
    for x, sx in ((-hx, -1), (hx, 1)):
        poly(n, [(x, 0, -hz), (x, 0, hz), (x, Ef, hz), (x, Eb, -hz)], GREY, (sx, 0, 0))
        poly(n, [(x - sx * 0.05, 0, -hz), (x - sx * 0.05, 0, hz), (x - sx * 0.05, Ef, hz), (x - sx * 0.05, Eb, -hz)], TM, (-sx, 0, 0))
    for x in (-hx, -1.75, 1.75, hx):
        box(n, x - 0.12, x + 0.12, 0, Ef, hz - 0.24, hz, TM)
    box(n, -hx - 0.1, hx + 0.1, Ef - 0.25, Ef, hz - 0.24, hz, TM)
    roof = [(-hx - 0.35, Eb - 0.35 * s, -hz - 0.35), (hx + 0.35, Eb - 0.35 * s, -hz - 0.35), (hx + 0.35, Ef + 0.55 * s, hz + 0.55), (-hx - 0.35, Ef + 0.55 * s, hz + 0.55)]
    poly(n, roof, TIN, (0, 1, -s))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in roof], TM, (0, -1, s))
    for x in np.arange(-hx, hx + 0.1, 0.8):
        beam(n, (x, Ef - 0.02, hz - 0.2), (x, Ef + 0.5 * s - 0.03, hz + 0.53), TM, 0.08)
    gaps(n, (hx, 0, -hz), (-hx, 0, -hz), (0, 0, -1), 0.2, Eb - 0.1, rng, share=0.3, missing=2)
    for x, sx in ((-hx, -1), (hx, 1)):
        gaps(n, (x, 0, -hz * sx), (x, 0, hz * sx), (sx, 0, 0), 0.2, lambda t, sx=sx: (Eb + (Ef - Eb) * (t / (2 * hz) if sx > 0 else 1 - t / (2 * hz))) - 0.1, rng, share=0.3, missing=1)
    # The wagon: bed and sideboards, the hay load in its racks, wheels, running gear, tongue, doubletree.
    wx = 1.0
    box(n, wx - 0.85, wx + 0.85, 1.0, 1.12, -1.8, 2.6, TM, bottom=True)
    for sz in (-1, 1):
        box(n, wx + sz * 0.85 - 0.04, wx + sz * 0.85 + 0.04, 1.12, 1.45, -1.8, 2.6, M["boxcar_red"], bottom=True)
    hay = Mesh()
    prism(hay, [(-0.95, 1.12), (0.95, 1.12), (1.15, 2.2), (0.7, 2.9), (-0.7, 2.9), (-1.15, 2.2)], -1.7, 2.5, M["hay"], M["hay"])
    put(n, hay, None, (wx, 0, 0))
    for z in (-1.85, 2.65):
        for x in (-0.8, -0.25, 0.25, 0.8):
            beam(n, (wx + x, 1.1, z), (wx + x * 1.2, 2.9, z), TM, 0.06)
        beam(n, (wx - 1.0, 2.9, z), (wx + 1.0, 2.9, z), TM, 0.07)
    for z, r in ((-1.2, 0.68), (1.9, 0.52)):
        for sx in (-1, 1):
            wagon_wheel(n, (wx + sx * 0.98, r, z), r, TM)
        beam(n, (wx - 1.1, r, z), (wx + 1.1, r, z), ST, 0.1)
        box(n, wx - 0.75, wx + 0.75, r + 0.05, 1.0, z - 0.12, z + 0.12, TM)
    beam(n, (wx, 0.75, -1.2), (wx, 0.62, 1.9), TM, 0.1)
    beam(n, (wx, 0.55, 2.0), (wx, 0.05, 6.0), TM, 0.1)
    beam(n, (wx - 0.75, 0.42, 3.3), (wx + 0.75, 0.42, 3.3), TM, 0.08)
    for x in (-0.6, 0.6):
        beam(n, (wx + x - 0.38, 0.38, 3.45), (wx + x + 0.38, 0.38, 3.45), TM, 0.06)
    beam(n, (wx - 0.6, 0.1, 5.8), (wx + 0.6, 0.1, 5.8), TM, 0.07)
    # The harness on its peg: the collar and the hanging traces and lines.
    c = Mesh()
    K.spoked(c, (0, 0, 0), 0.32, M["trim_brown"], n=8, spokes=0, t=0.09)
    put(n, c, rot(ry=90), (-hx + 0.12, 2.1, -0.6))
    for z in (-0.85, -0.6, -0.35):
        beam(n, (-hx + 0.12, 1.8, z), (-hx + 0.12, 0.6, z + 0.15), M["trim_brown"], 0.04)
    f = md.far
    box(f, -hx, hx, 0, Eb, -hz, hz, GREY, top=False)
    poly(f, [(-hx, Eb, -hz), (hx, Eb, -hz), (hx, Ef, hz), (-hx, Ef, hz)], TIN, (0, 1, -s))
    box(f, wx - 1.0, wx + 1.0, 0, 2.9, -1.8, 2.6, M["hay"])
    md.cols += [col_box(-hx, hx, Eb - 0.2, Ef + 0.3, -hz, hz), col_box(-hx, hx, 0, Eb, -hz, -hz + 0.2),
                col_box(-hx, -hx + 0.2, 0, Eb, -hz, hz), col_box(hx - 0.2, hx, 0, Eb, -hz, hz), col_box(wx - 1.1, wx + 1.1, 0, 2.9, -1.9, 2.7)]
    burnt_timber(md, (-hx, hx, -hz, hz), Eb, GREY, TIN, rng)
    W = md.wreck
    box(W, wx - 0.85, wx + 0.85, 0.3, 0.55, -1.8, 2.4, CH, bottom=False)
    A.heap(W, CH, wx, 0.3, 1.1, 1.3, rng, y=0.5)
    for z, r in ((-1.2, 0.68), (1.9, 0.52)):
        ring = Mesh()
        K.spoked(ring, (0, 0, 0), r, CH, n=10, spokes=0, t=0.06)
        put(W, ring, rot(rx=90), (wx - 1.3, 0.05, z))
        put(W, ring, rot(ry=90, rx=0, rz=12), (wx + 1.0, r - 0.1, z))
    beam(W, (wx, 0.3, 2.4), (wx + 0.6, 0.05, 5.6), CH, 0.1)
    md.wreck_cols.append(col_box(wx - 1.3, wx + 1.3, 0, 1.3, -1.9, 2.5))
    return md


def pump_trough():
    """The yard's hand pump on its stone platform, a cast-iron stand with its spout and handle, a
    bucket on the step, and the plank stock trough under the spout with its water."""
    rng = seeded("pump_trough")
    md = Model()
    n = md.near
    box(n, -0.9, 0.9, 0, 0.22, -0.9, 0.9, DR)
    cylinder(n, 0, 0, 0.1, 0.22, 1.2, 8, ST, top=None)
    cylinder(n, 0, 0, 0.14, 1.2, 1.32, 8, ST, top=ST, cone=0.08)
    box(n, -0.18, 0.18, 0.22, 0.32, -0.18, 0.18, ST)
    beam(n, (0, 1.0, 0.05), (0, 0.92, 0.42), ST, 0.07)
    beam(n, (0, 1.35, -0.02), (0, 1.62, -0.75), ST, 0.045)
    beam(n, (0, 1.32, 0.06), (0, 1.5, 0.12), ST, 0.03)
    A.tub(n, -1.25, 1.25, 0, 0.6, 0.95, 1.6, TM, t=0.06, floor=0.12)
    poly(n, [(-1.19, 0.48, 1.01), (1.19, 0.48, 1.01), (1.19, 0.48, 1.54), (-1.19, 0.48, 1.54)], M["water"], UP)
    for x in (-1.0, 1.0):
        box(n, x - 0.08, x + 0.08, 0, 0.08, 0.85, 1.7, TM)
    A.frustum(n, 0.55, -0.5, 0.13, 0.16, 0.22, 0.52, 8, M["galvanised"] if "galvanised" in M else ST, top=SH)
    f = md.far
    box(f, -0.9, 0.9, 0, 0.22, -0.9, 0.9, DR)
    box(f, -0.1, 0.1, 0.22, 1.3, -0.1, 0.1, ST)
    box(f, -1.25, 1.25, 0, 0.6, 0.95, 1.6, TM)
    md.cols += [col_box(-0.9, 0.9, 0, 0.22, -0.9, 0.9), col_box(-0.2, 0.2, 0, 1.4, -0.2, 0.45), col_box(-1.25, 1.25, 0, 0.6, 0.95, 1.6)]
    W = md.wreck
    A.scorch(W, (-1.3, 1.3, -1.0, 1.7), s=1.5)
    box(W, -0.9, 0.9, 0, 0.22, -0.9, 0.9, DR)
    body = Mesh()
    cylinder(body, 0, 0, 0.1, 0, 1.0, 8, ST, top=ST)
    beam(body, (0, 0.8, 0.05), (0, 0.72, 0.42), ST, 0.07)
    put(W, A.lay(body, rot(rz=72, ry=30), (0.2, 0.22, -0.3), sink=-0.02))
    for x0, x1, yaw in ((-1.3, -0.1, 12), (0.2, 1.3, -20)):
        h = Mesh()
        A.tub(h, x0, x1, 0, 0.35, 0.95, 1.6, CH, t=0.06, floor=0.08)
        put(W, h, rot(ry=yaw), pivot=((x0 + x1) / 2, 0, 1.25))
    md.debris += scatter(rng, (-1.2, 1.2, -0.8, 1.6), [TM, CH], 3, big=0.4)
    A.far_plate(md, (-1.2, 1.2, -0.9, 1.6), 0.3)
    md.wreck_cols.append(col_box(-1.3, 1.3, 0, 0.4, -0.9, 1.7))
    return md


def fence_split():
    """A worm fence 24 m long: eight zigzag panels of six split rails stacked at the corners, a
    pair of riders crossing over each inside corner to lock it."""
    rng = seeded("fence_split")
    md = Model()
    n = md.near
    N, step, off = 8, 3.0, 0.45
    corners = [(-12.0 + i * step, off if i % 2 else -off) for i in range(N + 1)]
    for i in range(N):
        (ax, az), (bx, bz) = corners[i], corners[i + 1]
        d = V((bx - ax, 0, bz - az)) / math.hypot(bx - ax, bz - az)
        for j in range(6):
            y = 0.12 + j * 0.2 + (i % 2) * 0.1
            jit = rng.uniform(-0.04, 0.04)
            beam(n, V((ax, y + jit, az)) - d * 0.25, V((bx, y - jit, bz)) + d * 0.25, TM, rng.uniform(0.1, 0.13))
        A.oriented_box(md.far, (ax, 0, az), (bx, 0, bz), 0.14, 1.3, TM)
        md.cols.append(A.col_oriented((ax, 0, az), (bx, 0, bz), 0.3, 1.4))
    for x, z in corners[1:-1]:
        for s in (-1, 1):
            beam(n, (x - 0.35, 0.0, z + s * 0.45), (x + 0.12, 1.75, z - s * 0.12), TM, 0.09)
    W = md.wreck
    A.scorch(W, (-12.5, 12.5, -1.1, 1.1), s=1.05)
    for i in range(N):
        (ax, az), (bx, bz) = corners[i], corners[i + 1]
        d = V((bx - ax, 0, bz - az)) / math.hypot(bx - ax, bz - az)
        for j in range(int(rng.integers(0, 3))):
            y = 0.1 + j * 0.2
            beam(W, V((ax, y, az)) - d * 0.2, V((bx, y, bz)) + d * 0.2, CH if rng.uniform() < 0.6 else TM, 0.11)
        for j in range(2):
            mx, mz = (ax + bx) / 2 + rng.uniform(-1, 1), (az + bz) / 2 + rng.uniform(-1.4, 1.4)
            a = rng.uniform(0, math.pi)
            beam(W, (mx - math.cos(a) * 1.6, 0.06, mz - math.sin(a) * 1.6), (mx + math.cos(a) * 1.6, 0.1, mz + math.sin(a) * 1.6), CH, 0.11)
    md.debris += scatter(rng, (-12, 12, -0.6, 0.6), [TM, CH], 3, big=0.5)
    F = md.wreck_far
    A.scorch(F, (-12.5, 12.5, -1.1, 1.1), s=1.05, n=8)
    box(F, -12, 12, 0, 0.3, -0.5, 0.5, CH)
    md.wreck_cols.append(col_box(-12, 12, 0, 0.4, -0.6, 0.6))
    return md


def fence_wire():
    """A post-and-wire fence 24 m long: locust posts every 3 m, four strands of barbed wire, and a
    five-bar wooden farm gate on heavy posts in the middle."""
    rng = seeded("fence_wire")
    md = Model()
    n = md.near
    posts = [-12.0, -9.0, -6.0, -3.0, 3.0, 6.0, 9.0, 12.0]
    for x in posts:
        lean = rng.uniform(-0.06, 0.06)
        beam(n, (x, 0, 0), (x + lean, 1.32, rng.uniform(-0.04, 0.04)), BA, 0.12)
    for x in (-1.9, 1.9):
        beam(n, (x, 0, 0), (x, 1.55, 0), TM, 0.2)
        cylinder(n, x, 0, 0.11, 1.55, 1.6, 6, TM, top=TM)
    for y in (0.35, 0.65, 0.95, 1.22):
        for a, b in ((-12.0, -1.9), (1.9, 12.0)):
            beam(n, (a, y, 0.07), (b, y - rng.uniform(0, 0.03), 0.07), ST, 0.018)
    GT = M["trim_white"]
    for y in np.linspace(0.3, 1.3, 5):
        beam(n, (-1.75, y, 0.12), (1.75, y, 0.12), GT, 0.07)
    for x in (-1.72, 1.72):
        beam(n, (x, 0.22, 0.12), (x, 1.38, 0.12), GT, 0.09)
    beam(n, (-1.7, 0.3, 0.2), (1.7, 1.3, 0.2), GT, 0.06)
    beam(n, (-0.05, 0.3, 0.2), (-0.05, 1.3, 0.2), GT, 0.06)
    f = md.far
    box(f, -12, -1.9, 0, 1.25, -0.03, 0.03, ST, top=False)
    box(f, 1.9, 12, 0, 1.25, -0.03, 0.03, ST, top=False)
    box(f, -1.9, 1.9, 0.2, 1.4, 0.08, 0.16, GT, top=False)
    md.cols += [col_box(-12.1, 12.1, 0, 1.35, -0.12, 0.25)]
    W = md.wreck
    A.scorch(W, (-12.5, 12.5, -1.0, 1.0), s=1.05)
    for x in posts:
        if rng.uniform() < 0.55:
            beam(W, (x, 0, 0), (x + rng.uniform(-0.1, 0.1), rng.uniform(0.3, 0.9), 0), CH, 0.12)
        else:
            beam(W, (x, 0.05, 0), (x + rng.uniform(-0.5, 0.5), 0.1, rng.uniform(0.9, 1.3) * (1 if rng.uniform() < 0.5 else -1)), CH, 0.12)
    for y in (0.15, 0.3):
        beam(W, (-12, y, 0.05), (-1.9, 0.02, 0.4), ST, 0.018)
        beam(W, (1.9, 0.02, -0.3), (12, y, 0.05), ST, 0.018)
    for x in (-1.9, 1.9):
        beam(W, (x, 0, 0), (x, rng.uniform(0.6, 1.1), 0), CH, 0.2)
    g = Mesh()
    for y in np.linspace(0.3, 1.3, 5):
        beam(g, (-1.75, y, 0), (1.75, y, 0), CH, 0.07)
    beam(g, (-1.7, 0.3, 0.05), (1.7, 1.3, 0.05), CH, 0.06)
    put(W, A.lay(g, rot(rx=-84, ry=8), (0.4, 0, 1.3), sink=0.0))
    md.debris += scatter(rng, (-12, 12, -0.5, 0.5), [TM, CH], 3, big=0.4)
    F = md.wreck_far
    A.scorch(F, (-12.5, 12.5, -1.0, 1.0), s=1.05, n=8)
    box(F, -12, 12, 0, 0.35, -0.05, 0.05, CH)
    md.wreck_cols.append(col_box(-12, 12, 0, 0.5, -0.4, 1.6))
    return md


# ---- the lumber camp

def sawmill():
    """A circular sawmill 30 m long under an open-sided tin roof on posts and king-post trusses, its
    floor on cribbing: the log carriage on its track, the headsaw, a log on the jack slip up from
    the deck; the boiler house at the east end with its boiler on a brick setting and a guyed steel
    stack (smoke0 at its mouth); the sawdust blown onto a pile, the bark slabs heaped, firewood."""
    rng = seeded("sawmill")
    md = Model()
    n = md.near
    L, hz, Fl, E, R = 15.0, 5.0, 1.4, 5.6, 7.6
    slope = (R - E) / hz
    for z in (-hz + 0.6, 0.0, hz - 0.6):
        box(n, -L, L, 0, Fl - 0.2, z - 0.3, z + 0.3, TM, top=False)
    box(n, -L, L, Fl - 0.2, Fl, -hz, hz, TM, bottom=True)
    xs = np.linspace(-L, L, 9)
    for x in xs:
        for s in (-1, 1):
            box(n, x - 0.15, x + 0.15, Fl, E, s * hz - 0.15, s * hz + 0.15, TM)
        beam(n, (x, E - 0.12, -hz), (x, E - 0.12, hz), TM, 0.22)
        beam(n, (x, E, -hz), (x, R - 0.15, 0), TM, 0.18)
        beam(n, (x, E, hz), (x, R - 0.15, 0), TM, 0.18)
        beam(n, (x, E - 0.12, 0), (x, R - 0.2, 0), TM, 0.16)
    for s in (-1, 1):
        box(n, -L, L, E - 0.3, E, s * hz - 0.15, s * hz + 0.15, TM, bottom=True)
        tails(n, -L, L, s * hz, s, E, 0.55, slope, every=2.0, t=0.1)
    A.ridge_roof(n, -L, L, hz, E, R, TIN, over=0.55)
    # Windbreak boards low along the north side.
    poly(n, [(-L, Fl, -hz - 0.16), (L, Fl, -hz - 0.16), (L, Fl + 1.6, -hz - 0.16), (-L, Fl + 1.6, -hz - 0.16)], GREY, (0, 0, -1))
    # The carriage on its track, the log on its knees; the headsaw and its arbor housing.
    for z in (-1.7, -0.5):
        beam(n, (-L + 0.5, Fl + 0.06, z), (L - 3.0, Fl + 0.06, z), ST, 0.08)
    box(n, -7.0, -2.0, Fl + 0.12, Fl + 0.55, -1.9, -0.3, TM, bottom=True)
    for x in (-6.4, -4.5, -2.6):
        box(n, x - 0.2, x + 0.2, Fl + 0.55, Fl + 1.4, -0.75, -0.3, ST)
    log(n, (-9.5, Fl + 1.05, -1.25), (-0.7, Fl + 1.05, -1.25), 0.48)
    disc = Mesh()
    K.disc(disc, M["saw"], (0, 0, 0), 1.15, n=16)
    put(n, disc, None, (0.4, Fl + 0.3, -0.12))
    put(n, disc, rot(ry=180), (0.4, Fl + 0.3, -0.16))
    box(n, -0.6, 1.4, Fl, Fl + 0.55, 0.0, 1.1, ST)
    box(n, -0.4, 1.2, 0, Fl - 0.2, -0.4, 1.4, ST, top=False)
    # The jack slip from the ground to the deck at the west end, a log on it.
    for z in (-1.7, -0.6):
        beam(n, (-L - 7.5, 0.1, z), (-L, Fl, z), TM, 0.26)
    for i in range(5):
        t = (i + 0.5) / 5
        x = -L - 7.5 + 7.5 * t
        beam(n, (x, 0.1 + (Fl - 0.1) * t - 0.2, -2.0), (x, 0.1 + (Fl - 0.1) * t - 0.2, -0.3), TM, 0.15)
    log(n, (-L - 4.0, 1.12, -2.3), (-L - 4.0, 1.1, 0.4), 0.42)
    # The boiler house: tin walls on three sides, open to the north, its boiler on a brick setting.
    bx0, bx1, bz0, bz1 = L, L + 6.5, -3.5, 3.0
    for (a, b, out) in (((bx1, bz0), (bx1, bz1), (1, 0, 0)), ((bx0, bz1), (bx1, bz1), (0, 0, 1))):
        poly(n, [(a[0], 0, a[1]), (b[0], 0, b[1]), (b[0], 3.3, b[1]), (a[0], 3.3 + (0 if out[0] else 0), a[1])], TIN, out)
    poly(n, [(bx0, 0, bz1), (bx1, 0, bz1), (bx1, 3.3, bz1), (bx0, 4.4, bz1)], TIN, (0, 0, 1))
    for x in (bx0 + 0.15, bx1 - 0.15):
        box(n, x - 0.12, x + 0.12, 0, 3.3 + (bx1 - x) / 6.5 * 1.1, bz0 - 0.12, bz0 + 0.12, TM)
    br = [(bx0 - 0.2, 4.5, bz0 - 0.4), (bx1 + 0.4, 3.2, bz0 - 0.4), (bx1 + 0.4, 3.2, bz1 + 0.4), (bx0 - 0.2, 4.5, bz1 + 0.4)]
    poly(n, br, TIN, (0.2, 1, 0))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in br], TM, (-0.2, -1, 0))
    box(n, bx0 + 0.6, bx1 - 0.9, 0, 1.0, -1.5, 0.9, BRK)
    A.drum_x(n, bx0 + 0.7, bx1 - 1.0, 1.75, -0.3, 0.9, ST, n=12)
    A.frustum(n, bx0 + 1.5, -0.3, 0.3, 0.3, 2.6, 3.2, 8, ST)
    sx, top, sz = SAW_STACK
    A.oriented_box(n, (bx1 - 1.3, 1.6, -0.3), (sx, 1.6, sz), 0.8, 0.9, ST)
    cylinder(n, sx, sz, 0.42, 0.0, top - 1.2, 10, ST)
    A.frustum(n, sx, sz, 0.45, 0.8, top - 1.2, top - 0.2, 10, ST)
    A.frustum(n, sx, sz, 0.8, 0.8, top - 0.2, top, 10, ST, top=SH)
    for a in (30, 150, 270):
        r = math.radians(a)
        beam(n, (sx, top - 3.0, sz), (sx + 7.5 * math.cos(r), 0.05, sz + 7.5 * math.sin(r)), ST, 0.025)
        box(n, sx + 7.5 * math.cos(r) - 0.12, sx + 7.5 * math.cos(r) + 0.12, 0, 0.4, sz + 7.5 * math.sin(r) - 0.12, sz + 7.5 * math.sin(r) + 0.12, TM)
    # The sawdust blower pipe to its pile, the slab pile, the boiler's firewood.
    beam(n, (1.0, Fl + 0.4, hz), (4.0, 4.4, hz + 4.5), ST, 0.32)
    A.heap(n, M["sawdust"], 5.0, hz + 6.2, 3.8, 3.3, rng, n=9)
    for i in range(14):
        R_ = rot(rng.uniform(-6, 6), rng.uniform(-20, 20) + (90 if i % 2 else 0), rng.uniform(-6, 6))
        n.faces += A.lay(K.plank(BA, rng.uniform(3.5, 5.0), rng.uniform(0.25, 0.4), 0.12, np.eye(3), (0, 0, 0)), R_,
                         (-7.0 + rng.uniform(-1.2, 1.2), 0, hz + 3.0 + rng.uniform(-1.2, 1.2)), sink=-0.13 * (i // 2)).faces
    box(n, bx0 + 0.8, bx1, 0, 1.3, bz1 + 0.6, bz1 + 1.7, BA)
    face_on(n, ((bx0 + 0.8 + bx1) / 2, 0, bz1 + 1.7), (0, 0, 1), -(bx1 - bx0 - 0.8) / 2, (bx1 - bx0 - 0.8) / 2, 0.0, 1.3, M["stack_ends"])
    f = md.far
    box(f, -L, L, 0, Fl, -hz, hz, TM, top=True)
    p = Mesh()
    prism(p, [(-hz - 0.5, E - 0.4), (hz + 0.5, E - 0.4), (0, R)], -L, L, TM, TIN, bottom=True)
    put(f, p, rot(ry=90))
    for x in (-L, L):
        for s in (-1, 1):
            box(f, x - 0.2, x + 0.2, Fl, E, s * hz - 0.2, s * hz + 0.2, TM, top=False)
    box(f, bx0, bx1, 0, 3.6, bz0, bz1, TIN)
    cylinder(f, sx, sz, 0.55, 0.0, top, 5, ST, top=SH)
    A.heap(f, M["sawdust"], 5.0, hz + 6.2, 3.8, 3.3, seeded("sawmill_far"), n=5)
    md.cols += [col_box(-L, L, 0, Fl, -hz, hz), col_box(-L, L, E - 0.3, R, -hz - 0.5, hz + 0.5),
                col_box(bx0, bx1, 0, 4.5, bz0, bz1), col_cyl(sx, sz, 0.6, 0, top, n=6)]
    for x in (-L, 0.0, L):
        for s in (-1, 1):
            md.cols.append(col_box(x - 0.2, x + 0.2, Fl, E, s * hz - 0.2, s * hz + 0.2))
    # The wreck: posts burnt to stumps, the roof's sheets fallen on the charred deck, the boiler
    # standing on its setting, the stack down across the yard, the sawdust burnt to a black heap.
    W = md.wreck
    A.scorch(W, (-L - 2, bx1, -hz - 1, hz + 6), s=1.05)
    box(W, -L, L, 0, Fl - 0.5, -hz, hz, CH, bottom=False)
    for x in xs:
        for s in (-1, 1):
            if rng.uniform() < 0.6:
                beam(W, (x, Fl - 0.5, s * hz), (x + rng.uniform(-0.3, 0.3), Fl + rng.uniform(0.3, 3.0), s * hz), CH, 0.28)
    for i in range(7):
        slab(W, TIN, rng.uniform(3, 5), rng.uniform(2, 4), rot(rng.uniform(-12, 12), rng.uniform(0, 180), rng.uniform(-16, 16)),
             (rng.uniform(-L + 2, L - 2), Fl - 0.2 + rng.uniform(0.3, 1.2), rng.uniform(-hz + 1, hz - 1)))
    for i in range(6):
        stick(W, rng, (rng.uniform(-L, L), Fl - 0.5, rng.uniform(-hz, hz)), rng.uniform(3, 6), up=(Fl - 0.4, Fl + 1.0))
    box(W, bx0 + 0.6, bx1 - 0.9, 0, 1.0, -1.5, 0.9, BRK)
    A.drum_x(W, bx0 + 0.7, bx1 - 1.0, 1.75, -0.3, 0.9, ST, n=12)
    K.low_walls(W, (bx0, bx1, bz0, bz1), 0.3, 1.4, TIN, rng, skip=(0,))
    st = Mesh()
    cylinder(st, 0, 0, 0.42, 0, top - 4.0, 10, ST, top=CH)
    put(W, A.lay(st, rot(rz=-90, ry=-35), (bx1 + 1.0, 0, 2.0), sink=0.1))
    cylinder(W, sx, sz, 0.42, 0.0, 2.6, 10, ST, tops=[2.6 - rng.uniform(0, 0.8) for _ in range(10)], inner=CH)
    A.heap(W, CH, 5.0, hz + 6.2, 3.8, 1.8, rng, n=9)
    md.debris += scatter(rng, (-L, L, -hz, hz), [TM, TIN, CH], 6)
    F = md.wreck_far
    A.scorch(F, (-L - 2, bx1, -hz - 1, hz + 6), s=1.05, n=8)
    box(F, -L, L, 0, Fl, -hz, hz, CH)
    box(F, bx0 + 0.6, bx1 - 0.9, 0, 2.6, -1.5, 0.9, ST)
    md.wreck_cols += [col_box(-L, L, 0, Fl + 0.6, -hz, hz), col_box(bx0 + 0.6, bx1 - 0.9, 0, 2.6, -1.5, 0.9)]
    return md


def log_deck():
    """A deck of hardwood saw logs on two skids, four rows of mixed sizes 0.5 to 1 m through and 6.5
    to 8 m long with ragged ends, a few big logs alongside, a cant hook leaning on the pile."""
    rng = seeded("log_deck")
    md = Model()
    n = md.near
    for x in (-2.6, 2.6):
        log(n, (x, 0.2, -3.0), (x, 0.2, 3.0), 0.2, n=6)
    rows, prev = [], None
    for count in (6, 5, 4, 2):
        if prev is None:
            rs = rng.uniform(0.28, 0.5, count)
            zs, z = [], -sum(rs)
            for r in rs:
                zs.append(z + r)
                z += 2 * r
            row = [(z_, 0.4 + r, r) for z_, r in zip(zs, rs)]
        else:
            row = []
            for i in range(count):
                a, b = prev[i], prev[i + 1]
                r = rng.uniform(0.26, 0.42)
                dz = (b[0] - a[0]) / 2
                y = max(a[1], b[1]) + math.sqrt(max((min(a[2], b[2]) + r) ** 2 - dz ** 2, 0.05))
                row.append(((a[0] + b[0]) / 2, y, r))
        for z, y, r in row:
            L0, L1 = -rng.uniform(3.2, 4.0), rng.uniform(3.2, 4.0)
            log(n, (L0, y, z), (L1, y + rng.uniform(-0.05, 0.05), z), r, r1=r * 0.92)
        rows.append(row)
        prev = row
    for z, r in ((3.8, 0.55), (4.95, 0.5)):
        log(n, (-3.5, r, z), (3.8, r, z + 0.2), r, r1=r * 0.9)
    beam(n, (3.9, 0.0, -1.0), (4.6, 2.1, -1.6), TM, 0.06)
    beam(n, (4.4, 1.6, -1.3), (4.75, 1.4, -1.7), ST, 0.05)
    lo = rows[0][0][0] - rows[0][0][2]
    hi = rows[0][-1][0] + rows[0][-1][2]
    ytop = max(y + r for y_row in rows for _, y, r in y_row)
    f = md.far
    p = Mesh()
    prism(p, [(lo, 0), (hi, 0), (hi * 0.4, ytop), (lo * 0.4, ytop)], -3.8, 3.8, BA, BA)
    put(f, p, rot(ry=-90))
    box(f, -3.5, 3.8, 0, 1.0, 3.3, 5.5, BA)
    md.cols += [moved(col_prism([(lo, 0), (hi, 0), (hi * 0.4, ytop), (lo * 0.4, ytop)], -3.8, 3.8), rot(ry=-90)),
                col_box(-3.5, 3.8, 0, 1.1, 3.2, 5.5)]
    W = md.wreck
    A.scorch(W, (-4.0, 4.0, lo - 0.5, 5.6), s=1.2)
    for z, y, r in rows[0]:
        k = CH if rng.uniform() < 0.6 else BA
        log(W, (-3.6, y, z), (3.6, y, z), r, k=k, end=CH, n=7)
    for i in range(5):
        r = rng.uniform(0.28, 0.4)
        z = rng.uniform(lo - 2.5, hi + 2.5)
        a = rng.uniform(-25, 25)
        dx = 3.6 * math.cos(math.radians(a))
        dz = 3.6 * math.sin(math.radians(a))
        log(W, (-dx, r, z - dz), (dx, r, z + dz), r, k=CH, end=CH, n=7)
    A.heap(W, CH, 0.0, 0.0, 1.4, 1.8, rng, y=0.8)
    log(W, (-3.5, 0.5, 4.2), (3.8, 0.5, 4.4), 0.5, k=CH, end=CH, n=7)
    md.debris += scatter(rng, (-3.6, 3.6, lo, hi), [BA, CH], 3, big=0.6)
    F = md.wreck_far
    A.scorch(F, (-4.0, 4.0, lo - 0.5, 5.6), s=1.2, n=8)
    box(F, -3.6, 3.6, 0, 0.9, lo, hi, CH)
    md.wreck_cols.append(col_box(-3.6, 3.6, 0, 1.0, lo - 2, hi + 2))
    return md


def lumber_stacks():
    """The stacking yard: two stickered piles of sawn boards 5 m long, each layer on three stickers,
    the ends ragged, a board roof on top, and a low heap of edgings beside them."""
    rng = seeded("lumber_stacks")
    md = Model()
    n = md.near
    LB = M["lumber"]
    for cz in (-1.7, 1.7):
        for x in (-2.0, 0.0, 2.0):
            box(n, x - 0.1, x + 0.1, 0, 0.3, cz - 1.3, cz + 1.3, TM)
        y = 0.3
        for j in range(10):
            a, b = -2.5 + rng.uniform(-0.18, 0.1), 2.5 + rng.uniform(-0.1, 0.18)
            box(n, a, b, y, y + 0.1, cz - 1.2, cz + 1.2, LB, top=j == 9)
            y += 0.1
            if j < 9:
                for x in (-2.2, 0.0, 2.2):
                    box(n, x - 0.03, x + 0.03, y, y + 0.05, cz - 1.2, cz + 1.2, TM, top=False)
                y += 0.05
        slab(n, TM, 5.6, 2.8, rot(0, 0, 4), (0, y + 0.18, cz), t=0.06)
    for i in range(8):
        R_ = rot(rng.uniform(-6, 6), rng.uniform(-15, 15), rng.uniform(-5, 5))
        n.faces += A.lay(K.plank(BA if i % 2 else LB, rng.uniform(3.0, 4.5), 0.2, 0.06, np.eye(3), (0, 0, 0)), R_,
                         (rng.uniform(-1, 1), 0, 4.2 + rng.uniform(-0.5, 0.5)), sink=-0.06 * (i // 2)).faces
    f = md.far
    for cz in (-1.7, 1.7):
        box(f, -2.5, 2.5, 0, 1.9, cz - 1.2, cz + 1.2, LB)
    md.cols += [col_box(-2.6, 2.6, 0, 2.1, -2.9, -0.5), col_box(-2.6, 2.6, 0, 2.1, 0.5, 2.9)]
    W = md.wreck
    A.scorch(W, (-3.0, 3.0, -3.0, 4.8), s=1.2)
    for cz in (-1.7, 1.7):
        box(W, -2.5, 2.5, 0, 0.35, cz - 1.2, cz + 1.2, CH)
        A.heap(W, CH, rng.uniform(-0.5, 0.5), cz, 1.6, 1.1, rng, y=0.35)
        for i in range(4):
            R_ = rot(rng.uniform(-14, 14), rng.uniform(0, 180), rng.uniform(-20, 20))
            W.faces += A.lay(K.plank(CH if i % 2 else LB, 4.5, 0.2, 0.1, np.eye(3), (0, 0, 0)), R_,
                             (rng.uniform(-1.5, 1.5), 0, cz + rng.uniform(-1, 1)), sink=-0.25).faces
    md.debris += scatter(rng, (-2.5, 2.5, -2.9, 2.9), [LB, CH], 4, big=0.6)
    F = md.wreck_far
    A.scorch(F, (-3.0, 3.0, -3.0, 4.8), s=1.2, n=8)
    box(F, -2.5, 2.5, 0, 0.8, -2.9, 2.9, CH)
    md.wreck_cols.append(col_box(-2.5, 2.5, 0, 1.0, -2.9, 2.9))
    return md


def bunkhouse():
    """The camp's bunkhouse: 14 m by 6 m of grey board and batten on piers, a tar-paper roof sagging
    along its ridge over rafter tails, four windows a side, a brick flue and a stovepipe, the door
    at the east gable with its steps and stoop roof, a wash bench and a rain barrel."""
    rng = seeded("bunkhouse")
    md = Model()
    n = md.near
    hx, hz, E, R, sag = 7.0, 3.0, 3.4, 5.3, 0.2
    TP = M["tarpaper"]
    box(n, -hx, hx, 0.3, E, -hz, hz, GREY, top=False)
    for x in np.linspace(-hx + 0.3, hx - 0.3, 5):
        for z in (-hz + 0.25, hz - 0.25):
            box(n, x - 0.2, x + 0.2, 0, 0.3, z - 0.2, z + 0.2, FS)
    sag_roof(n, -hx, hx, hz, E, R, TP, over=0.4, sag=sag, segs=4)
    gable_ends(n, -hx, hx, hz, E, R, GREY)
    slope = (R - E) / hz
    for s in (-1, 1):
        tails(n, -hx, hx, s * hz, s, E, 0.38, slope, every=0.8, t=0.08, eave_at=lambda x: eave_dip(x, -hx, hx, E, sag))
        for x in (-4.8, -1.6, 1.6, 4.8):
            window(n, (x, 2.0, s * hz), (0, 0, s), 0.8, 1.0, TM, GL)
    door(n, (hx, 0.6, 0.4), (1, 0, 0), 0.9, 2.0, GREY, TM)
    stairs(n, (hx, 0, 0.4), (1, 0, 0), 1.2, 0.6, 2, TM)
    slab(n, TP, 1.0, 1.8, rot(0, 0, -15), (hx + 0.45, 2.85, 0.4), t=0.06)
    window(n, (-hx, 2.0, 0), (-1, 0, 0), 0.8, 1.0, TM, GL)
    window(n, (hx, E + 0.7, -0.8), (1, 0, 0), 0.5, 0.5, TM, GL, panes=(1, 1))
    box(n, -2.3, -1.7, R - 1.1, R + 0.8, -1.0, -0.4, BRK)
    cylinder(n, 3.2, 1.3, 0.1, R - 0.9, R + 0.7, 6, ST, top=ST)
    for s in (-1, 1):
        gaps(n, (-hx, 0, s * hz), (hx, 0, s * hz), (0, 0, s), 0.4, E - 0.1, rng, share=0.08, missing=1)
    gaps(n, (-hx, 0, hz), (-hx, 0, -hz), (-1, 0, 0), E + 0.1, lambda t: E + (R - E) * (1 - abs(t - hz) / hz) - 0.25, rng, share=0.2, missing=1)
    box(n, hx - 3.5, hx - 1.2, 0.7, 0.8, hz + 0.05, hz + 0.45, TM)
    for x in (hx - 3.3, hx - 1.4):
        box(n, x - 0.05, x + 0.05, 0, 0.7, hz + 0.2, hz + 0.3, TM)
    A.frustum(n, hx - 2.8, hz + 0.25, 0.22, 0.25, 0.8, 0.95, 8, M["galvanised"] if "galvanised" in M else ST, top=SH)
    barrel(n, hx + 0.6, -hz + 0.2, 0.32, 0.9, TM, lid=M["water"])
    f = md.far
    far_house(f, hx, hz, E, R, GREY, TP)
    box(f, -2.3, -1.7, R - 1.0, R + 0.8, -1.0, -0.4, BRK)
    md.cols += [col_house(hx, hz, E, R), col_box(-2.3, -1.7, R - 1.1, R + 0.8, -1.0, -0.4)]
    burnt_timber(md, (-hx, hx, -hz, hz), E, GREY, TP, rng, chimneys=[(-2.0, -0.7, R + 0.8, BRK, 0.3)], piers=FS, floor=0.3)
    box(md.wreck, 2.8, 3.6, 0, 0.9, 0.9, 1.6, ST)
    return md


def cookhouse():
    """The camp cookhouse: 10 m by 7 m of weathered clapboard under a tin roof, a big fieldstone
    chimney on the west gable, a porch along the front with a wash bench, a dinner bell on its post
    and a stack of stove wood."""
    rng = seeded("cookhouse")
    md = Model()
    n = md.near
    hx, hz, E, R = 5.0, 3.5, 3.2, 5.3
    SD = M["siding"]
    box(n, -hx, hx, 0.25, E, -hz, hz, SD, top=False)
    for x in (-hx + 0.25, 0.0, hx - 0.25):
        for z in (-hz + 0.25, hz - 0.25):
            box(n, x - 0.2, x + 0.2, 0, 0.25, z - 0.2, z + 0.2, FS)
    A.ridge_roof(n, -hx, hx, hz, E, R, TIN, over=0.4, ends=SD)
    slope = (R - E) / hz
    tails(n, -hx, hx, -hz, -1, E, 0.38, slope, every=0.8, t=0.08)
    # The chimney: a wide stepped base, the shaft up past the ridge, a cap.
    cx = -hx - 0.55
    box(n, cx - 0.55, cx + 0.55, 0, 2.2, -1.05, 1.05, FS, top=True)
    box(n, cx - 0.4, cx + 0.4, 2.2, R + 1.2, -0.6, 0.6, FS, top=False)
    box(n, cx - 0.5, cx + 0.5, R + 1.2, R + 1.35, -0.7, 0.7, DR)
    poly(n, [(cx - 0.28, R + 1.36, -0.4), (cx + 0.28, R + 1.36, -0.4), (cx + 0.28, R + 1.36, 0.4), (cx - 0.28, R + 1.36, 0.4)], SH, UP)
    for x in (-3.0, 0.5, 3.2):
        window(n, (x, 1.8, -hz), (0, 0, -1), 0.8, 1.1, M["trim_white"], GL)
    for x in (-3.0, 3.0):
        window(n, (x, 1.8, hz), (0, 0, 1), 0.8, 1.1, M["trim_white"], GL)
    door(n, (0.0, 0.5, hz), (0, 0, 1), 1.0, 2.0, M["door_green"], M["trim_white"])
    window(n, (hx, 1.8, 0.0), (1, 0, 0), 0.8, 1.1, M["trim_white"], GL)
    # The porch.
    pz = hz + 2.2
    box(n, -hx, hx, 0.3, 0.5, hz, pz, TM)
    for x in (-hx + 0.15, 0.0, hx - 0.15):
        box(n, x - 0.1, x + 0.1, 0.5, 2.9, pz - 0.3, pz - 0.1, TM)
    box(n, -hx, hx, 2.9, 3.05, pz - 0.3, pz - 0.1, TM, bottom=True)
    pr = [(-hx - 0.2, 3.35, hz), (hx + 0.2, 3.35, hz), (hx + 0.2, 2.95, pz + 0.3), (-hx - 0.2, 2.95, pz + 0.3)]
    poly(n, pr, TIN, (0, 1, 0.18))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in pr], TM, (0, -1, -0.18))
    for x in np.linspace(-hx, hx, 9):
        beam(n, (x, 3.25, hz), (x, 2.88, pz + 0.28), TM, 0.08)
    stairs(n, (2.0, 0, pz), (0, 0, 1), 1.3, 0.5, 2, TM)
    railing(n, (-hx + 0.15, 0.5, pz - 0.2), (1.25, 0.5, pz - 0.2), 0.85, TM, gap=0.35)
    railing(n, (2.75, 0.5, pz - 0.2), (hx - 0.15, 0.5, pz - 0.2), 0.85, TM, gap=0.35)
    for x in (-hx, hx):
        for z in (-hz, hz):
            box(n, x - 0.07, x + 0.07, 0.25, E, z - 0.07, z + 0.07, M["trim_white"])
    # The woodshed lean-to on the back wall, its stove wood stacked under it.
    wz = -hz - 2.4
    for x in (-3.8, -0.4, 3.0):
        beam(n, (x, 0, wz + 0.1), (x, 2.2, wz + 0.1), TM, 0.12)
    lr = [(-4.1, 2.95, -hz), (3.3, 2.95, -hz), (3.3, 2.15, wz - 0.3), (-4.1, 2.15, wz - 0.3)]
    poly(n, lr, TIN, (0, 1, -0.33))
    poly(n, [(p[0], p[1] - 0.06, p[2]) for p in lr], TM, (0, -1, 0.33))
    for x in np.arange(-3.6, 3.0, 0.7):
        beam(n, (x, 2.9, -hz), (x, 2.2, wz), TM, 0.07)
    box(n, -3.6, 2.8, 0, 1.6, wz + 0.4, -hz - 0.15, BA)
    face_on(n, (-0.4, 0, wz + 0.4), (0, 0, -1), -3.2, 3.2, 0.0, 1.6, M["stack_ends"])
    box(n, -4.2, -2.0, 0.95, 1.05, hz + 0.1, hz + 0.5, TM)
    A.frustum(n, -3.6, hz + 0.3, 0.22, 0.25, 1.05, 1.2, 8, ST, top=SH)
    beam(n, (hx + 1.5, 0, pz - 0.4), (hx + 1.5, 3.6, pz - 0.4), TM, 0.14)
    A.frustum(n, hx + 1.5, pz - 0.4, 0.18, 0.1, 3.25, 3.55, 8, ST, top=ST)
    box(n, hx + 0.3, hx + 1.2, 0, 1.4, -2.8, 1.0, BA)
    face_on(n, (hx + 1.2, 0, -0.9), (1, 0, 0), -1.9, 1.9, 0.0, 1.4, M["stack_ends"])
    f = md.far
    far_house(f, hx, hz, E, R, SD, TIN)
    box(f, cx - 0.45, cx + 0.45, 0, R + 1.3, -0.7, 0.7, FS)
    box(f, -hx, hx, 0, 3.1, hz, pz, SD, top=False)
    poly(f, [(-hx, 3.1, hz), (hx, 3.1, hz), (hx, 3.1, pz), (-hx, 3.1, pz)], TIN, UP)
    md.cols += [col_house(hx, hz, E, R), col_box(cx - 0.55, cx + 0.55, 0, R + 1.35, -1.05, 1.05), col_box(-hx, hx, 0, 3.4, hz, pz + 0.3),
                col_box(-4.1, 3.3, 0, 2.95, wz - 0.3, -hz)]
    box(f, -3.8, 3.0, 0, 2.6, wz, -hz, BA)
    burnt_timber(md, (-hx, hx, -hz, hz), E, SD, TIN, rng, chimneys=[(cx, 0.0, R + 1.2, FS, 0.45)], piers=FS, floor=0.25)
    W = md.wreck
    box(W, cx - 0.55, cx + 0.55, 0, 2.2, -1.05, 1.05, FS)
    box(W, 1.0, 2.4, 0, 0.9, -2.2, -1.4, ST)
    for i in range(3):
        stick(W, rng, (rng.uniform(-hx, hx), 0, pz - 0.3), 2.4, t=0.16)
    return md


def camp_stable():
    """The camp stable: 11 m by 6 m of grey board and batten under tin, four stall doors to the
    front, a hay door and its hood in the east gable with hay spilled below, a hitching rail."""
    rng = seeded("camp_stable")
    md = Model()
    n = md.near
    hx, hz, E, R = 5.5, 3.0, 3.0, 5.4
    box(n, -hx, hx, 0, E, -hz, hz, GREY, top=False)
    A.ridge_roof(n, -hx, hx, hz, E, R, TIN, over=0.45, ends=GREY)
    slope = (R - E) / hz
    for s in (-1, 1):
        tails(n, -hx, hx, s * hz, s, E, 0.42, slope, every=0.85, t=0.08)
        battens(n, (-hx, 0, s * hz), (hx, 0, s * hz), (0, 0, s), 0.0, E, GREY)
        battens(n, (s * hx, 0, -hz), (s * hx, 0, hz), (s, 0, 0), 0.0, lambda t: E + (R - E) * (1 - abs(t - hz) / hz), GREY)
    for x in (-3.9, -1.3, 1.3, 3.9):
        door(n, (x, 0.0, hz), (0, 0, 1), 1.3, 2.2, GREY, TM)
        beam(n, (x - 0.6, 1.15, hz + 0.06), (x + 0.6, 1.15, hz + 0.06), TM, 0.06)
        beam(n, (x - 0.6, 0.1, hz + 0.06), (x + 0.6, 2.1, hz + 0.06), TM, 0.05)
    door(n, (hx, E + 0.1, 0), (1, 0, 0), 1.2, 1.2, GREY, TM)
    beam(n, (hx, R - 0.3, 0), (hx + 1.1, R - 0.3, 0), TM, 0.14)
    beam(n, (hx + 1.0, R - 0.3, 0), (hx + 1.0, E + 0.8, 0), ST, 0.02)
    slab(n, TIN, 1.1, 1.6, rot(0, 0, -25), (hx + 0.5, R + 0.15, 0), t=0.05)
    A.heap(n, M["hay"], hx + 1.4, 0.4, 1.3, 0.8, rng)
    window(n, (-hx, 1.6, 0), (-1, 0, 0), 0.7, 0.6, TM, SH, panes=(1, 2))
    for x in (-2.5, 2.5):
        window(n, (x, 2.0, -hz), (0, 0, -1), 0.7, 0.5, TM, SH, panes=(2, 1))
    gaps(n, (-hx, 0, -hz), (hx, 0, -hz), (0, 0, -1), 0.15, E - 0.1, rng, share=0.25, missing=2)
    gaps(n, (-hx, 0, hz), (-hx, 0, -hz), (-1, 0, 0), 0.15, lambda t: E + (R - E) * (1 - abs(t - hz) / hz) - 0.25, rng, share=0.25, missing=1)
    for x in (-4.0, 0.0, 4.0):
        beam(n, (x, 0, hz + 2.6), (x, 1.15, hz + 2.6), TM, 0.14)
    beam(n, (-4.2, 1.05, hz + 2.6), (4.2, 1.05, hz + 2.6), TM, 0.1)
    f = md.far
    far_house(f, hx, hz, E, R, GREY, TIN)
    md.cols.append(col_house(hx, hz, E, R))
    burnt_timber(md, (-hx, hx, -hz, hz), E, GREY, TIN, rng)
    return md


def log_loader():
    """An A-frame log loader: two poles leaning to an apex 10.5 m up, guyed back to stakes, the boom
    reaching out over the landing, the cable down to tongs on a log, and the hoisting engine on its
    sled: a vertical boiler with its stack and two winch drums."""
    rng = seeded("log_loader")
    md = Model()
    n = md.near
    apex = (0.0, 10.5, 1.2)
    for x in (-2.6, 2.6):
        log(n, (x, 0, -0.6), apex, 0.2, n=7, r1=0.14)
    log(n, (-1.55, 4.3, 0.1), (1.55, 4.3, 0.1), 0.11, n=6)
    for x in (-6.0, 6.0):
        beam(n, apex, (x, 0.2, -9.0), ST, 0.03)
        box(n, x - 0.15, x + 0.15, 0, 0.5, -9.15, -8.85, TM)
    tip = (0.0, 6.6, 9.0)
    log(n, (0, 0.6, 1.0), tip, 0.16, n=6, r1=0.12)
    box(n, -0.5, 0.5, 0, 0.6, 0.5, 1.5, TM)
    beam(n, apex, tip, ST, 0.03)
    beam(n, tip, (0.0, 1.9, 9.6), ST, 0.03)
    beam(n, (0.0, 1.9, 9.6), (-0.3, 1.0, 9.65), ST, 0.05)
    beam(n, (0.0, 1.9, 9.6), (0.3, 1.0, 9.65), ST, 0.05)
    log(n, (-3.6, 0.45, 9.7), (3.6, 1.05, 9.9), 0.42, r1=0.38)
    # The engine on its sled.
    ex, ez = 4.6, -3.8
    for x in (ex - 0.8, ex + 0.8):
        log(n, (x, 0.15, ez - 2.2), (x, 0.15, ez + 2.2), 0.15, n=6)
    box(n, ex - 1.0, ex + 1.0, 0.3, 0.45, ez - 2.0, ez + 2.0, TM)
    cylinder(n, ex, ez - 1.0, 0.55, 0.45, 2.8, 10, ST, top=ST)
    cylinder(n, ex, ez - 1.0, 0.13, 2.8, 4.7, 6, ST, top=SH)
    for dz in (0.6, 1.5):
        A.drum_x(n, ex - 0.7, ex + 0.7, 1.0, ez + dz, 0.32, ST, n=10)
        A.drum_x(n, ex - 0.8, ex - 0.7, 1.0, ez + dz, 0.45, ST, n=10)
        A.drum_x(n, ex + 0.7, ex + 0.8, 1.0, ez + dz, 0.45, ST, n=10)
    for x in (ex - 0.85, ex + 0.85):
        box(n, x - 0.04, x + 0.04, 0.45, 1.5, ez + 0.2, ez + 1.9, ST)
    beam(n, (ex, 1.3, ez + 1.05), apex, ST, 0.025)
    f = md.far
    for x in (-2.6, 2.6):
        A.oriented_box(f, (x, 0, -0.6), (apex[0] + x * 0.1, apex[1], apex[2]), 0.3, 0.3, BA)
    A.oriented_box(f, (0, 0.6, 1.0), tip, 0.25, 0.25, BA)
    box(f, ex - 1.0, ex + 1.0, 0, 2.8, ez - 2.0, ez + 2.0, ST)
    md.cols += [A.col_oriented((x, 0, -0.6), (apex[0] + x * 0.1, apex[1], apex[2]), 0.45, 0.45) for x in (-2.6, 2.6)]
    md.cols += [A.col_oriented((0, 0.6, 1.0), tip, 0.35, 0.35), col_box(ex - 1.0, ex + 1.0, 0, 2.9, ez - 2.2, ez + 2.2)]
    W = md.wreck
    A.scorch(W, (-3.5, 6.5, -6.5, 10.5), s=1.1)
    log(W, (-2.6, 0.2, -0.6), (-6.5, 0.25, 6.0), 0.2, k=CH, end=CH, n=7)
    log(W, (2.6, 0.2, -0.6), (1.0, 0.2, 5.5), 0.18, k=CH, end=CH, n=7)
    log(W, (1.2, 0.2, 6.2), (3.6, 0.2, 9.5), 0.15, k=CH, end=CH, n=7)
    log(W, (0, 0.18, 1.0), (-1.5, 0.18, 9.5), 0.16, k=CH, end=CH, n=6)
    log(W, (-3.6, 0.42, 9.7), (3.6, 0.42, 9.9), 0.42, k=CH, end=CH, n=7)
    box(W, ex - 1.0, ex + 1.0, 0.0, 0.3, ez - 2.0, ez + 2.0, CH)
    cylinder(W, ex, ez - 1.0, 0.55, 0.3, 2.65, 10, ST, top=CH)
    for dz in (0.6, 1.5):
        A.drum_x(W, ex - 0.7, ex + 0.7, 0.85, ez + dz, 0.32, ST, n=10)
    for x in (-6.0, 6.0):
        beam(W, (x, 0.2, -9.0), (x * 0.3, 0.05, -1.5), ST, 0.03)
    md.debris += scatter(rng, (-2.5, 2.5, -1.0, 9.0), [BA, CH], 3, big=0.6)
    F = md.wreck_far
    A.scorch(F, (-3.5, 6.5, -6.5, 10.5), s=1.1, n=8)
    box(F, ex - 1.0, ex + 1.0, 0, 2.6, ez - 2.0, ez + 2.0, ST)
    box(F, -3.6, 3.6, 0, 0.8, 9.2, 10.2, CH)
    md.wreck_cols += [col_box(ex - 1.0, ex + 1.0, 0, 2.6, ez - 2.0, ez + 2.0), col_box(-3.6, 3.6, 0, 0.8, 9.2, 10.2)]
    return md


def log_car():
    """A skeleton log car 10.4 m over its end sills on two arch-bar trucks, standard gauge with its
    wheels on y = 0, its bunks and stakes carrying four logs chained down."""
    rng = seeded("log_car")
    md = Model()
    n = md.near
    L = 5.2
    TI = M["truck_iron"]
    for x in (-3.5, 3.5):
        A.truck(n, x)
    for z in (-0.35, 0.35):
        box(n, -L, L, 0.98, 1.24, z - 0.13, z + 0.13, TM, bottom=True)
    for s in (-1, 1):
        a, b = sorted((s * (L - 0.25), s * L))
        box(n, a, b, 0.9, 1.26, -1.2, 1.2, TM, bottom=True)
        A.coupler(n, s * L, s, k=TI)
    for x in (-3.5, 3.5):
        box(n, x - 0.18, x + 0.18, 1.24, 1.48, -1.35, 1.35, TM, bottom=True)
        for z in (-1.26, 1.26):
            beam(n, (x, 1.24, z), (x, 2.45, z * 1.04), TM, 0.11)
    logs = [(-0.82, 0.42), (0.0, 0.4), (0.8, 0.44)]
    for z, r in logs:
        log(n, (-4.9 + rng.uniform(-0.2, 0.2), 1.48 + r, z), (4.9 + rng.uniform(-0.2, 0.2), 1.48 + r, z), r, r1=r * 0.93)
    ytop = 1.48 + 0.42 + math.sqrt((0.42 + 0.38) ** 2 - 0.41 ** 2)
    log(n, (-4.8, ytop, -0.41), (4.7, ytop, -0.41), 0.38, r1=0.35)
    for x in (-2.0, 2.0):
        pts = [(x, 1.4, -1.28), (x, 2.3, -1.28), (x, ytop + 0.42, -0.5), (x, ytop + 0.3, 0.4), (x, 2.4, 1.28), (x, 1.4, 1.28)]
        for a, b in zip(pts, pts[1:]):
            beam(n, a, b, ST, 0.035)
    A.brake_wheel(n, (L + 0.15, 1.9, -0.9), TI)
    f = md.far
    box(f, -L, L, 0.0, 1.3, -1.0, 1.0, TI, top=False)
    box(f, -4.9, 4.9, 1.3, ytop + 0.4, -1.3, 1.3, BA)
    md.cols.append(col_box(-L - 0.5, L + 0.5, 0, ytop + 0.4, -1.4, 1.4))
    W = md.wreck
    A.scorch(W, (-L, L, -1.5, 4.0), s=1.1)
    A.truck_lo(W, -3.5)
    A.truck_lo(W, 3.5)
    for s in (-1, 1):
        h = Mesh()
        x0, x1 = sorted((0.1 * s, s * L))
        box(h, x0, x1, 0.98, 1.24, -0.5, 0.5, CH, bottom=True)
        put(W, h, rot(rz=s * 6.0), pivot=(0, 1.0, 0))
    for i, (z, r) in enumerate(((1.9, 0.42), (2.8, 0.4), (3.6, 0.44))):
        a = rng.uniform(-8, 8)
        dx, dz = 4.8 * math.cos(math.radians(a)), 4.8 * math.sin(math.radians(a))
        log(W, (-dx, r, z - dz), (dx, r, z + dz), r, k=CH, end=CH, n=7)
    log(W, (-4.6, 1.6, 0.0), (4.4, 1.2, -0.2), 0.38, k=CH, end=CH, n=7)
    md.debris += scatter(rng, (-L, L, -1.0, 1.0), [TM, CH], 3, big=0.6)
    F = md.wreck_far
    A.scorch(F, (-L, L, -1.5, 4.0), s=1.1, n=8)
    box(F, -L, L, 0, 1.2, -1.0, 1.0, CH)
    box(F, -4.8, 4.8, 0, 0.8, 1.5, 4.0, CH)
    md.wreck_cols += [col_box(-L, L, 0, 1.6, -1.0, 1.0), col_box(-4.8, 4.8, 0, 0.9, 1.5, 4.0)]
    return md


# ---- the hideout at a dead mine

def ruin_bent(m, x, top, half, rng, k=TM, t=0.3, lean=0.0, skip=0.2):
    """A tipple's trestle bent across Z at x, posts battered out at the foot, some braces gone, the
    whole leaning lean degrees about its foot."""
    b = Mesh()

    def at(y, s):
        return V((0, y, s * (half + 0.07 * (top - y))))
    for s in (-1, 1):
        beam(b, at(0.0, s), at(top, s), k, t)
        box(b, -0.45, 0.45, 0, 0.4, at(0, s)[2] - 0.45, at(0, s)[2] + 0.45, M["concrete"])
    levels = list(np.arange(0.0, top - 1.0, 3.5)) + [top]
    for y0, y1 in zip(levels, levels[1:]):
        if rng.uniform() > skip:
            beam(b, at(y1, -1), at(y1, 1), k, t * 0.75)
        if rng.uniform() > skip:
            beam(b, at(y0, -1), at(y1, 1), k, t * 0.55)
        if rng.uniform() > skip:
            beam(b, at(y0, 1), at(y1, -1), k, t * 0.55)
    return put(m, b, rot(rz=lean), (x, 0, 0))


def ruin_wall(m, p, q, out, y0, y1, rng, k, inner=None, panel=0.55, gone=0.22, short=0.2):
    """A board wall in panels from p to q between y0 and y1: some panels gone, some broken off at
    the foot, each with its inside face, so the ruin reads through its holes."""
    p, q, out = V(p), V(q), V(out)
    length = float(np.linalg.norm(q - p))
    d = (q - p) / length
    count = max(1, int(round(length / panel)))
    for i in range(count):
        u = rng.uniform()
        if u < gone:
            continue
        lo = y0 + (rng.uniform(0.6, 2.6) if u < gone + short else 0.0)
        hi = y1 - (rng.uniform(0.0, 0.8) if rng.uniform() < 0.15 else 0.0)
        a, b = p + d * length * i / count, p + d * length * (i + 1) / count
        poly(m, [a + UP * lo, b + UP * lo, b + UP * hi, a + UP * hi], k, out)
        ai, bi = a - out * 0.06, b - out * 0.06
        poly(m, [ai + UP * lo, bi + UP * lo, bi + UP * hi, ai + UP * hi], TM if inner is None else inner, -out)


def tipple_ruin():
    """A dead mine's tipple, abandoned: a board house 16 m by 10 m sagging off its bents 7 m up, a
    third of its boards gone, its rusted roof sagged and holed; one bent leaning, braces missing;
    the gallery broken mid-span with its far half down in the weeds, the bin hanging over a rusted
    track, roof sheets lying about."""
    rng = seeded("tipple_ruin")
    md = Model()
    n = md.near
    hx, hz, Fl, E, R = 8.0, 5.0, 7.0, 11.4, 13.6
    BW, RT = GREY, TIN
    for x, lean in ((-7.4, 5.0), (-2.5, 1.0), (2.5, -0.5), (7.4, 0.0)):
        ruin_bent(n, x, Fl, 3.8, rng, lean=lean)
    for z in (-3.8, 3.8):
        beam(n, (-7.4 + 0.6, Fl - 3.6, z), (7.4, Fl - 3.4, z), TM, 0.24)
    h = Mesh()
    xs = np.arange(-hx, hx, 0.55)
    for x in xs:
        if rng.uniform() < 0.12:
            continue
        box(h, x, x + 0.5, Fl - 0.25, Fl, -hz, hz, TM, bottom=True)
    for z in (-hz, 0.0, hz):
        box(h, -hx, hx, Fl - 0.6, Fl - 0.25, z - 0.18, z + 0.18, TM, bottom=True)
    ruin_wall(h, (-hx, Fl, hz), (hx, Fl, hz), (0, 0, 1), 0, E - Fl, rng, BW)
    ruin_wall(h, (hx, Fl, -hz), (-hx, Fl, -hz), (0, 0, -1), 0, E - Fl, rng, BW)
    ruin_wall(h, (hx, Fl, hz), (hx, Fl, -hz), (1, 0, 0), 0, E - Fl, rng, BW, gone=0.3)
    ruin_wall(h, (-hx, Fl, -hz), (-hx, Fl, hz), (-1, 0, 0), 0, E - Fl, rng, BW)
    for x, s in ((-hx, -1), (hx, 1)):
        poly(h, [(x, E, -hz), (x, E, hz), (x, R, 0)], BW, (s, 0, 0))
    for x in (-hx, -hx / 2, 0.0, hx / 2, hx):
        for s in (-1, 1):
            box(h, x - 0.12, x + 0.12, Fl, E, s * hz - 0.12, s * hz + 0.12, TM)
    drop = {(1, 1), (2, 1), (4, -1), (3, -1)}
    sag_roof(h, -hx, hx, hz, E, R, RT, over=0.45, sag=0.9, segs=6, drop=drop)
    for x in np.linspace(-hx + 0.4, hx - 0.4, 9):
        for s in (-1, 1):
            beam(h, (x, eave_dip(x, -hx, hx, E, 0.9), s * hz), (x, R - dip(x, -hx, hx, 0.9) - 0.15, 0), TM, 0.14)
    A.bin_and_chute(h, -3.0, 0.0, Fl - 0.6, M["tin_dust"])
    A.bin_and_chute(h, 3.5, 0.0, Fl - 0.6, M["tin_dust"])
    put(n, h, rot(rz=-3.5, rx=1.2), pivot=(hx, Fl, 0))
    # The track under it, rusted, a tie in three gone.
    for z in (-0.72, 0.72):
        beam(n, (-16, 0.2, z), (20, 0.2, z), M["rust"], 0.1)
    for i, x in enumerate(np.arange(-15.5, 20, 1.2)):
        if i % 3 != 1:
            box(n, x - 0.12, x + 0.12, 0.0, 0.14, -1.25, 1.25, M["ties"] if "ties" in M else TM, top=True)
    # The gallery: its first span up from the house to a bent, broken off; the second down in the weeds.
    A.truss_run(n, (hx, Fl + 1.0, 0.0), (18.0, 4.6, 0.0), 2.2, 1.8, TM, panel=3.3, t=0.14)
    ruin_bent(n, 17.5, 4.6, 1.0, rng, skip=0.1)
    g = Mesh()
    A.truss_run(g, (0, 0, 0), (12, 0, 0), 2.2, 1.8, TM, panel=3.0, t=0.14)
    for i in range(3):
        if i != 1:
            slab(g, RT, 3.8, 2.6, np.eye(3), (2.0 + i * 4.0, 1.85, 0), t=0.05)
    put(n, A.lay(g, rot(rz=-14, ry=8, rx=6), (25.0, 0, 0.6), sink=0.2))
    for i in range(6):
        slab(n, RT, rng.uniform(1.6, 2.6), rng.uniform(0.8, 1.2), rot(rng.uniform(-18, 18), rng.uniform(0, 180), rng.uniform(-25, 25)),
             (rng.uniform(-12, 12), 0.25 + rng.uniform(0, 0.4), rng.uniform(6.5, 11) * (1 if i % 2 else -1)), t=0.05)
    A.heap(n, M["coal"], -11.5, 3.0, 3.0, 1.2, rng)
    f = md.far
    p = Mesh()
    box(p, -hx, hx, Fl, E, -hz, hz, BW, top=False)
    prism(p, [(-hz, E), (hz, E), (0, R - 0.6)], -hx, hx, BW, RT)
    put(f, moved(p, rot(ry=90)), rot(rz=-3.5), pivot=(hx, Fl, 0))
    for x in (-7.4, 7.4):
        box(f, x - 0.3, x + 0.3, 0, Fl, -4.3, 4.3, TM, top=False)
    A.oriented_box(f, (hx, Fl + 1.0, 0), (18.0, 4.6, 0), 2.2, 1.8, TM)
    box(f, 19, 31, 0, 1.6, -1.2, 2.4, TM)
    md.cols += [col_box(-hx, hx, Fl - 1.2, R, -hz, hz), col_box(17.0, 18.0, 0, 4.6, -1.4, 1.4)]
    for x in (-7.4, -2.5, 2.5, 7.4):
        md.cols.append(col_box(x - 0.4, x + 0.4, 0, Fl - 0.6, -4.6, 4.6))
    md.cols.append(A.col_oriented((hx, Fl + 1.0, 0), (18.0, 4.6, 0), 2.2, 1.8))
    # The wreck: bents burnt to stumps, the house down as a char heap under its sheets, the
    # gallery's spans charred where they lie, the track left.
    W = md.wreck
    A.scorch(W, (-hx - 2, 20, -hz - 2, hz + 2), s=1.05)
    for x in (-7.4, -2.5, 2.5, 7.4):
        for s in (-1, 1):
            z = s * 4.1
            beam(W, (x, 0, z), (x + rng.uniform(-0.3, 0.3), rng.uniform(0.8, 3.6), z * 0.98), CH, 0.3)
            box(W, x - 0.45, x + 0.45, 0, 0.4, z - 0.45, z + 0.45, M["concrete"])
    A.heap(W, CH, -2.0, 0.0, 5.5, 2.6, rng, n=9)
    A.heap(W, M["tin_dust"], 3.5, 0.6, 2.4, 1.6, rng)
    for i in range(7):
        slab(W, RT if i % 2 else CH, rng.uniform(2.5, 4.0), rng.uniform(1.5, 2.5),
             rot(rng.uniform(-20, 20), rng.uniform(0, 180), rng.uniform(-25, 25)), (rng.uniform(-6, 6), rng.uniform(1.0, 2.0), rng.uniform(-3, 3)))
    for i in range(6):
        stick(W, rng, (rng.uniform(-hx, hx), 0, rng.uniform(-hz, hz)), rng.uniform(4, 7), up=(0.5, 2.4))
    for z in (-0.72, 0.72):
        beam(W, (-16, 0.2, z), (20, 0.2, z), M["rust"], 0.1)
    g2 = Mesh()
    A.truss_run(g2, (0, 0, 0), (12, 0, 0), 2.2, 1.6, CH, panel=6.0, t=0.14)
    put(W, A.lay(g2, rot(rz=-10, ry=8, rx=8), (25.0, 0, 0.6), sink=0.25))
    beam(W, (17.5, 0, -1.0), (16.0, 0.3, 3.0), CH, 0.3)
    md.debris += scatter(rng, (-hx, hx, -hz, hz), [BW, RT, CH], 6)
    F = md.wreck_far
    A.scorch(F, (-hx - 2, 20, -hz - 2, hz + 2), s=1.05, n=8)
    box(F, -hx, hx, 0, 2.4, -hz, hz, CH)
    box(F, 19, 31, 0, 1.2, -1.2, 2.4, CH)
    md.wreck_cols += [col_box(-hx, hx, 0, 2.6, -hz, hz), col_box(19, 31, 0, 1.4, -1.2, 2.4)]
    return md


def hill(m, rng=None, k_face=None, k_top=None):
    """The mine portal's hillside: a jagged rock and earth face 16 m wide leaning back over the
    portal, its top sloping away into the ground 14 m behind; the portal's slot left open."""
    k_face = EA if k_face is None else k_face
    k_top = M["sod"] if k_top is None else k_top
    tops = [(-8.0, 1.2), (-5.5, 4.2), (-2.6, 5.9), (0.0, 6.6), (2.6, 5.8), (5.5, 3.9), (8.0, 1.0)]

    def back(y):
        return -1.4 * y / 6.6
    for (xa, ya), (xb, yb) in zip(tops, tops[1:]):
        if xa >= -2.6 and xb <= 2.6:
            # Over the portal: the face from the cap's earth up.
            poly(m, [(xa, 3.8, back(3.8)), (xb, 3.8, back(3.8)), (xb, yb, back(yb)), (xa, ya, back(ya))], k_face, (0, 0.3, 1))
        else:
            poly(m, [(xa, 0, 0), (xb, 0, 0), (xb, yb, back(yb)), (xa, ya, back(ya))], k_face, (0, 0.3, 1))
        poly(m, [(xa, ya, back(ya)), (xb, yb, back(yb)), (xb * 1.3, 0, -14.0), (xa * 1.3, 0, -14.0)], k_top, (0, 1, -0.4))
    for x, y, s in ((-8.0, 1.2, -1), (8.0, 1.0, 1)):
        poly(m, [(x, 0, 0), (x, y, back(y)), (x * 1.3, 0, -14.0)], k_top, (s, 0.4, 0))
    # The cut each side of the portal, back to the timbers.
    for s in (-1, 1):
        poly(m, [(s * 2.6, 0, 0), (s * 1.75, 0, -0.9), (s * 1.75, 3.8, -0.9), (s * 2.6, 3.8, back(3.8))], k_face, (-s, 0, 0.4))
    poly(m, [(-2.6, 3.8, back(3.8)), (2.6, 3.8, back(3.8)), (1.75, 3.8, -0.9), (-1.75, 3.8, -0.9)], k_face, (0, -1, 0))


def mine_portal():
    """The dead mine's drift mouth: a timber set and its lagging in a cut into a rock and earth
    hillside, boarded across with one board gone and one hanging, a blank warning board, the narrow
    track out to a rusted mine car, a spoil pile."""
    rng = seeded("mine_portal")
    md = Model()
    n = md.near
    hill(n)
    poly(n, [(-1.75, 0, -0.9), (1.75, 0, -0.9), (1.75, 3.8, -0.9), (-1.75, 3.8, -0.9)], SH, (0, 0, 1))
    for x in (-1.45, 1.45):
        box(n, x - 0.17, x + 0.17, 0, 3.0, -0.85, -0.5, TM)
    box(n, -1.85, 1.85, 3.0, 3.35, -0.85, -0.45, TM, bottom=True)
    for x in np.linspace(-1.6, 1.6, 7):
        beam(n, (x, 3.42, -0.45), (x, 3.42, -2.0), TM, 0.13)
    for i, y in enumerate(np.linspace(0.35, 2.7, 7)):
        if i == 4:
            continue
        a = rng.uniform(-3, 3) if i != 2 else -24
        n.faces += moved(K.plank(TM, 3.2, 0.24, 0.05, np.eye(3), (0, 0, 0)), rot(rz=a), (0.0, y, -0.4)).faces
    box(n, 2.9, 4.1, 1.6, 2.3, 0.4, 0.46, TM, bottom=True)
    for x in (3.0, 4.0):
        beam(n, (x, 0, 0.5), (x, 2.0, 0.5), TM, 0.09)
    for z in (-0.3, 0.3):
        beam(n, (z, 0.12, -0.6), (z, 0.12, 10.0), M["rust"], 0.06)
    for z in np.arange(-0.3, 10.0, 0.9):
        box(n, -0.55, 0.55, 0.0, 0.1, z - 0.08, z + 0.08, TM)
    # The mine car: a rusted tub on four small wheels, on the rails.
    A.tub(n, -0.5, 0.5, 0.25, 1.0, 6.4, 7.8, M["rust"], t=0.05, floor=0.4)
    for z in (6.7, 7.5):
        for x in (-0.33, 0.33):
            K.wheel(n, (x, 0.18, z), 0.18, 0.06, M["rust"], n=8)
    A.heap(n, EA, 5.6, 6.0, 3.2, 1.9, rng)
    A.heap(n, M["coal"], -5.0, 5.0, 2.2, 1.0, rng)
    for x, z, r in ((-6.2, -0.6, 0.8), (6.5, -0.2, 0.6), (-3.8, -2.4, 0.7)):
        A.heap(n, M["stone"], x, z, r, r * 1.2, rng, n=5)
    f = md.far
    tops = [(-8.0, 1.2), (0.0, 6.6), (8.0, 1.0)]
    for (xa, ya), (xb, yb) in zip(tops, tops[1:]):
        poly(f, [(xa, 0, 0), (xb, 0, 0), (xb, yb, -1.4 * yb / 6.6), (xa, ya, -1.4 * ya / 6.6)], EA, (0, 0.3, 1))
        poly(f, [(xa, ya, -1.4 * ya / 6.6), (xb, yb, -1.4 * yb / 6.6), (xb * 1.3, 0, -14.0), (xa * 1.3, 0, -14.0)], M["sod"], (0, 1, -0.4))
    poly(f, [(-1.6, 0, 0.05), (1.6, 0, 0.05), (1.6, 3.2, 0.05), (-1.6, 3.2, 0.05)], SH, (0, 0, 1))
    A.heap(f, EA, 5.6, 6.0, 3.2, 1.9, seeded("mine_portal_far"), n=5)
    md.cols += [moved(col_prism([(0, 0), (14, 0), (1.4, 6.6), (0, 2.0)], -8.0, 8.0), rot(ry=90)), col_box(-0.5, 0.5, 0, 1.0, 6.4, 7.8)]
    W = md.wreck
    hill(W)
    A.scorch(W, (-3.0, 3.0, -0.5, 8.5), s=1.2)
    A.heap(W, EA, 0.0, 0.2, 2.6, 2.8, rng, n=8)
    A.heap(W, M["stone"], 1.0, 0.6, 1.4, 1.6, rng, n=6)
    for i in range(6):
        stick(W, rng, (rng.uniform(-2.0, 2.0), 0, rng.uniform(0.5, 3.0)), rng.uniform(2.0, 3.4), t=0.2, up=(0.2, 1.8))
    A.tub(W, -0.5, 0.5, 0.25, 0.9, 6.4, 7.8, CH, t=0.05, floor=0.4)
    for z in (-0.3, 0.3):
        beam(W, (z, 0.12, 1.5), (z, 0.12, 10.0), M["rust"], 0.06)
    A.heap(W, EA, 5.6, 6.0, 3.2, 1.9, rng)
    md.debris += scatter(rng, (-1.8, 1.8, 0.0, 3.0), [TM, CH], 4, big=0.6)
    F = md.wreck_far
    A.scorch(F, (-3.0, 3.0, -0.5, 8.5), s=1.2, n=8)
    for (xa, ya), (xb, yb) in zip(tops, tops[1:]):
        poly(F, [(xa, 0, 0), (xb, 0, 0), (xb, yb, -1.4 * yb / 6.6), (xa, ya, -1.4 * ya / 6.6)], EA, (0, 0.3, 1))
        poly(F, [(xa, ya, -1.4 * ya / 6.6), (xb, yb, -1.4 * yb / 6.6), (xb * 1.3, 0, -14.0), (xa * 1.3, 0, -14.0)], M["sod"], (0, 1, -0.4))
    md.wreck_cols += [moved(col_prism([(0, 0), (14, 0), (1.4, 6.6), (0, 2.0)], -8.0, 8.0), rot(ry=90)), col_box(-2.5, 2.5, 0, 2.6, -0.5, 2.5)]
    return md


def still():
    """A hideout's moonshine still under its lean-to: a copper pot of about 300 litres on a stone
    firebox, its cap and arm to the worm barrel and its spout, four mash barrels, jugs, sacks, a
    split-wood pile; the lean-to's tin roof on poles with brush thrown over it."""
    rng = seeded("still")
    md = Model()
    n = md.near
    CU = M["copper"]
    for x in (-2.4, 2.4):
        log(n, (x, 0, 1.8), (x, 2.75, 1.8), 0.09, n=6)
        log(n, (x, 0, -1.8), (x, 2.0, -1.8), 0.09, n=6)
    for z, y in ((1.8, 2.75), (-1.8, 2.0)):
        log(n, (-2.7, y, z), (2.7, y, z), 0.08, n=6)
    rf = [(-2.8, 2.88, 2.2), (2.8, 2.88, 2.2), (2.8, 1.95, -2.2), (-2.8, 1.95, -2.2)]
    poly(n, rf, TIN, (0, 1, 0.4))
    poly(n, [(p[0], p[1] - 0.06, p[2]) for p in rf], TM, (0, -1, -0.4))
    A.heap(n, BRUSH, -1.6, -1.2, 1.3, 2.9, rng, y=2.25)
    A.heap(n, BRUSH, 1.8, -0.6, 1.1, 3.05, rng, y=2.4)
    box(n, -0.8, 0.8, 0, 0.75, -0.55, 0.55, FS, top=True)
    face_on(n, (0, 0, 0.55), (0, 0, 1), -0.32, 0.32, 0.05, 0.45, SH, lift=0.012)
    A.frustum(n, 0, 0, 0.55, 0.7, 0.75, 1.1, 12, CU)
    A.frustum(n, 0, 0, 0.7, 0.62, 1.1, 1.45, 12, CU)
    A.frustum(n, 0, 0, 0.62, 0.3, 1.45, 1.62, 12, CU)
    A.frustum(n, 0, 0, 0.26, 0.32, 1.62, 1.85, 10, CU)
    A.frustum(n, 0, 0, 0.32, 0.12, 1.85, 2.0, 10, CU, top=CU)
    beam(n, (0.25, 1.9, 0.0), (1.95, 1.25, 0.25), CU, 0.07)
    barrel(n, 2.35, 0.25, 0.42, 1.05, M["staves"], lid=M["water"])
    beam(n, (2.75, 0.3, 0.3), (3.15, 0.25, 0.55), CU, 0.04)
    jug(n, 3.15, 0.7)
    for x, z in ((-1.8, -1.0), (-1.7, 0.2), (-0.8, -1.4), (0.5, -1.45)):
        barrel(n, x, z, 0.4, 0.95, M["staves"], lid=TM)
    for x, z in ((1.2, 1.3), (1.5, 1.55), (1.0, 1.65), (-0.6, 1.4), (-0.3, 1.6), (3.4, -0.6)):
        jug(n, x, z)
    for i, (x, z) in enumerate(((-2.0, 1.2), (-1.6, 1.4))):
        box(n, x - 0.3, x + 0.3, 0, 0.32, z - 0.22, z + 0.22, M["canvas"])
    box(n, -2.3, -1.2, 0.32, 0.6, 1.1, 1.5, M["canvas"])
    box(n, 2.8, 4.4, 0, 0.9, -2.3, -1.3, BA)
    face_on(n, (3.6, 0, -1.3), (0, 0, 1), -0.8, 0.8, 0, 0.9, M["stack_ends"])
    f = md.far
    poly(f, rf, TIN, (0, 1, 0.4))
    poly(f, [(p[0], p[1] - 0.06, p[2]) for p in rf], TM, (0, -1, -0.4))
    cylinder(f, 0, 0, 0.7, 0, 1.9, 6, CU, top=CU)
    box(f, -2.2, -0.4, 0, 0.95, -1.8, 0.6, M["staves"])
    cylinder(f, 2.35, 0.25, 0.42, 0, 1.05, 5, M["staves"], top=M["staves"])
    md.cols += [col_box(-2.8, 2.8, 1.9, 3.0, -2.2, 2.2), col_box(-2.3, 2.8, 0, 2.0, -1.9, 1.7)]
    W = md.wreck
    A.scorch(W, (-3.0, 4.4, -2.4, 2.4), s=1.5)
    box(W, -0.8, 0.8, 0, 0.45, -0.55, 0.55, FS)
    A.heap(W, M["stone"], 0.3, 0.6, 0.7, 0.6, rng, n=5)
    pot = Mesh()
    A.frustum(pot, 0, 0, 0.55, 0.7, 0, 0.35, 10, CU)
    A.frustum(pot, 0, 0, 0.7, 0.62, 0.35, 0.7, 10, CU, tops=[0.7 - rng.uniform(0, 0.3) for _ in range(10)])
    put(W, A.lay(pot, rot(rz=80, ry=40), (-0.2, 0, 1.4), sink=0.1))
    for x, z in ((-1.8, -1.0), (-1.7, 0.2), (-0.8, -1.4), (0.5, -1.45), (2.35, 0.25)):
        cylinder(W, x, z, 0.38, 0, 0.5, 8, CH, tops=[rng.uniform(0.15, 0.5) for _ in range(8)], inner=CH)
    for x in (-2.4, 2.4):
        log(W, (x, 0, -1.8), (x, rng.uniform(0.8, 1.6), -1.8), 0.09, k=CH, end=CH, n=6)
    slab(W, TIN, 5.0, 3.0, rot(rng.uniform(-6, 6), 8, 9), (0.3, 0.55, 0.6), t=0.04)
    beam(W, (-2.7, 0.2, 2.1), (2.6, 0.7, 1.4), CH, 0.14)
    md.debris += scatter(rng, (-2.4, 2.4, -1.8, 1.8), [CU, M["staves"], CH], 4, big=0.5)
    A.far_plate(md, (-2.6, 2.6, -1.8, 1.8), 0.6)
    md.wreck_cols.append(col_box(-2.6, 2.6, 0, 0.8, -1.8, 1.8))
    return md


SHELTER = (18.0, 11.0, 12.6, 11.0)


def plane_shelter():
    """A camouflaged plane shelter 36 m wide and 22 m deep, open to the front (+Z): log posts along
    the back and sides, a timber truss across the front 10.8 m clear under it, pole rafters falling
    to 11 m at the back, a net of brush laid over them hanging ragged down the sides and front. The
    Balmoral (27.2 m span, 9.4 m tall) parks under it with 4.4 m a side."""
    rng = seeded("plane_shelter")
    md = Model()
    n = md.near
    hx, hz, YF, YB = SHELTER
    s = (YF - YB) / (2 * hz)

    def roof_y(z):
        return YB + (z + hz) * s
    posts = [(x, -hz) for x in np.linspace(-hx, hx, 7)] + [(sx * hx, z) for sx in (-1, 1) for z in (-hz / 2, 0.0, hz / 2, hz)]
    for x, z in posts:
        log(n, (x, 0, z), (x, roof_y(z) - (1.8 if z == hz else 0.15), z), 0.22, n=7, r1=0.18)
    A.truss_run(n, (-hx, YF - 1.8, hz), (hx, YF - 1.8, hz), 0.5, 1.8, TM, panel=3.0, t=0.18)
    beam(n, (-hx, YB - 0.1, -hz), (hx, YB - 0.1, -hz), TM, 0.3)
    for sx in (-1, 1):
        beam(n, (sx * hx, YB - 0.1, -hz), (sx * hx, YF - 0.1, hz), TM, 0.28)
        beam(n, (sx * hx, YF - 5.0, hz), (sx * (hx - 3.0), YF - 1.8, hz), TM, 0.2)
    for x in np.linspace(-hx, hx, 13):
        log(n, (x, YF + 0.05, hz + 0.4), (x, YB + 0.05, -hz - 0.4), 0.11, n=6)
    # The cover: a grid of brush panels, each corner nudged, a gap here and there.
    cols, rows = 6, 4
    gx = np.linspace(-hx - 0.6, hx + 0.6, cols + 1)
    gz = np.linspace(-hz - 0.6, hz + 0.6, rows + 1)
    jit = {(i, j): rng.uniform(-0.12, 0.25) for i in range(cols + 1) for j in range(rows + 1)}
    for i in range(cols):
        for j in range(rows):
            if (i, j) in ((1, 2), (4, 1)):
                continue
            pts = [(gx[a], roof_y(gz[b]) + 0.25 + jit[(a, b)], gz[b]) for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))]
            poly(n, pts, BRUSH, (0, 1, -s))
            poly(n, [(p[0], p[1] - 0.05, p[2]) for p in pts], BRUSH, (0, -1, s))
    for i in range(12):
        x, z = rng.uniform(-hx + 1, hx - 1), rng.uniform(-hz + 1, hz - 1)
        A.heap(n, BRUSH, x, z, rng.uniform(1.2, 2.4), roof_y(z) + rng.uniform(0.8, 1.4), rng, y=roof_y(z) + 0.25)
    # Ragged drapes down the sides and a short fringe along the front.
    for sx in (-1, 1):
        zs = np.linspace(-hz - 0.6, hz + 0.6, 9)
        for za, zb in zip(zs, zs[1:]):
            ha, hb = rng.uniform(1.5, 4.5), rng.uniform(1.5, 4.5)
            x = sx * (hx + 0.6)
            pts = [(x, roof_y(za) + 0.25 - ha, za), (x, roof_y(zb) + 0.25 - hb, zb), (x, roof_y(zb) + 0.25, zb), (x, roof_y(za) + 0.25, za)]
            poly(n, pts, BRUSH, (sx, 0, 0))
            poly(n, [(p[0] - sx * 0.05, p[1], p[2]) for p in pts], BRUSH, (-sx, 0, 0))
    xs = np.linspace(-hx - 0.6, hx + 0.6, 13)
    for xa, xb in zip(xs, xs[1:]):
        ha, hb = rng.uniform(0.5, 1.3), rng.uniform(0.5, 1.3)
        z = hz + 0.6
        pts = [(xa, YF + 0.25 + 0.6 * s - ha, z), (xb, YF + 0.25 + 0.6 * s - hb, z), (xb, YF + 0.3 + 0.6 * s, z), (xa, YF + 0.3 + 0.6 * s, z)]
        poly(n, pts, BRUSH, (0, 0, 1))
        poly(n, [(p[0], p[1], p[2] - 0.05) for p in pts], BRUSH, (0, 0, -1))
    xs = np.linspace(-hx - 0.6, hx + 0.6, 9)
    for xa, xb in zip(xs, xs[1:]):
        ha, hb = rng.uniform(1.0, 3.0), rng.uniform(1.0, 3.0)
        z = -hz - 0.6
        pts = [(xa, YB + 0.25 - 0.6 * s - ha, z), (xb, YB + 0.25 - 0.6 * s - hb, z), (xb, YB + 0.25 - 0.6 * s, z), (xa, YB + 0.25 - 0.6 * s, z)]
        poly(n, pts, BRUSH, (0, 0, -1))
        poly(n, [(p[0], p[1], p[2] + 0.05) for p in pts], BRUSH, (0, 0, 1))
    for x in (-hx - 1.5, hx + 1.5):
        for z in (-hz - 1.5, hz + 1.5):
            beam(n, (x * 0.98, roof_y(z * 0.95) + 0.2, z * 0.95), (x, 0.05, z), ST, 0.025)
    f = md.far
    lo = [(-hx, YB, -hz), (hx, YB, -hz), (hx, YF, hz), (-hx, YF, hz)]
    poly(f, [(x, y + 0.4, z) for x, y, z in lo], BRUSH, (0, 1, -s))
    poly(f, lo, BRUSH, (0, -1, s))
    for sx in (-1, 1):
        poly(f, [(sx * hx, YB - 3.0, -hz), (sx * hx, YF - 3.0, hz), (sx * hx, YF + 0.4, hz), (sx * hx, YB + 0.4, -hz)], BRUSH, (sx, 0, 0))
        for z in (-hz, hz):
            box(f, sx * hx - 0.25, sx * hx + 0.25, 0, roof_y(z), z - 0.25, z + 0.25, BA, top=False)
    box(f, -hx, hx, YF - 1.8, YF, hz - 0.25, hz + 0.25, TM, top=False)
    for x, z in posts:
        md.cols.append(col_box(x - 0.25, x + 0.25, 0, roof_y(z), z - 0.25, z + 0.25))
    md.cols.append(col_box(-hx, hx, YF - 1.8, YF, hz - 0.35, hz + 0.35))
    md.cols.append(moved(col_prism([(-hz - 0.6, YF - 0.2 + 0.6 * s), (hz + 0.6, YB - 0.2 - 0.6 * s), (hz + 0.6, YB + 1.6), (-hz - 0.6, YF + 1.6)], -hx - 0.6, hx + 0.6), rot(ry=90)))
    W = md.wreck
    A.scorch(W, (-hx - 1, hx + 1, -hz - 1, hz + 1), s=1.0)
    for x, z in posts:
        if rng.uniform() < 0.6:
            log(W, (x, 0, z), (x + rng.uniform(-0.2, 0.2), rng.uniform(1.0, 6.5), z), 0.2, k=CH, end=CH, n=6)
        else:
            log(W, (x, 0.2, z), (x + rng.uniform(-6, 6), 0.2, z + rng.uniform(-6, 6)), 0.18, k=CH, end=CH, n=6)
    for i in range(8):
        slab(W, BRUSH if i % 3 == 0 else CH, rng.uniform(5, 9), rng.uniform(3, 6),
             rot(rng.uniform(-8, 8), rng.uniform(0, 180), rng.uniform(-10, 10)), (rng.uniform(-hx + 4, hx - 4), rng.uniform(0.3, 1.0), rng.uniform(-hz + 3, hz - 3)), t=0.1)
    for a, b in ((-hx, -2.0), (1.0, hx)):
        t_ = Mesh()
        A.truss_run(t_, (0, 0, 0), (b - a, 0, 0), 0.5, 1.6, CH, panel=4.5, t=0.18)
        put(W, A.lay(t_, rot(rx=rng.uniform(70, 85), ry=rng.uniform(-8, 8)), (a, 0, hz + 1.0), sink=0.1))
    for i in range(5):
        A.heap(W, CH, rng.uniform(-hx + 3, hx - 3), rng.uniform(-hz + 3, hz - 3), rng.uniform(1.5, 2.5), rng.uniform(0.5, 1.0), rng)
    md.debris += scatter(rng, (-hx, hx, -hz, hz), [TM, BA, CH], 6, big=1.2)
    F = md.wreck_far
    A.scorch(F, (-hx - 1, hx + 1, -hz - 1, hz + 1), s=1.0, n=8)
    for x, z in posts[::3]:
        box(F, x - 0.3, x + 0.3, 0, 4.0, z - 0.3, z + 0.3, CH, top=False)
    box(F, -hx + 2, hx - 2, 0, 0.6, -hz + 2, hz - 2, CH)
    md.wreck_cols.append(col_box(-hx + 2, hx - 2, 0, 0.8, -hz + 2, hz - 2))
    return md


def fuel_dump():
    """A hideout's fuel dump: fifteen 55 gallon drums standing in rows in three paints, four lying on
    a timber rack under a canvas tarpaulin on a pole frame, a hand pump in one, a low wall of
    sandbags. It burns with a blast."""
    rng = seeded("fuel_dump")
    md = Model()
    n = md.near
    paints = [M["drum_red"], M["drum_olive"], M["drum_grey"]]
    for j, z in enumerate((-2.6, -1.98, -1.36)):
        for i in range(5):
            x = -3.0 + i * 0.62 + rng.uniform(-0.04, 0.04)
            drum(n, x, z + rng.uniform(-0.03, 0.03), paints[int(rng.integers(3))])
    for z in (0.55, 1.45):
        box(n, -3.2, 0.2, 0, 0.22, z - 0.1, z + 0.1, TM)
    for i in range(4):
        d = Mesh()
        drum(d, 0, 0, paints[i % 3])
        put(n, d, rot(rx=90), (-2.75 + i * 0.68, 0.52, 1.44))
    for x in (-3.6, 0.6):
        for z in (-3.1, 2.1):
            beam(n, (x, 0, z), (x, 2.2, z), BA, 0.1)
    beam(n, (-3.8, 2.75, -0.5), (0.8, 2.75, -0.5), BA, 0.1)
    for x in (-3.6, 0.6):
        beam(n, (x, 2.2, -3.1), (x, 2.75, -0.5), BA, 0.08)
        beam(n, (x, 2.2, 2.1), (x, 2.75, -0.5), BA, 0.08)
    CV = M["canvas"]
    for zs, ze in ((-0.5, -3.35), (-0.5, 2.35)):
        for xa, xb, dy in ((-3.9, -1.6, -0.08), (-1.6, 0.9, 0.0)):
            pts = [(xa, 2.83 + dy, zs), (xb, 2.83, zs), (xb, 2.05, ze), (xa, 2.05 + dy * 2, ze)]
            poly(n, pts, CV, (0, 1, 0.4 * np.sign(ze)))
            poly(n, [(p[0], p[1] - 0.04, p[2]) for p in pts], CV, (0, -1, -0.4 * np.sign(ze)))
    poly(n, [(-3.9, 2.05, -3.35), (-1.0, 2.05, -3.35), (-1.2, 1.2, -3.4), (-3.9, 1.5, -3.4)], CV, (0, 0, -1))
    for x, z in ((-4.4, -4.1), (1.4, -4.1), (-4.4, 3.1), (1.4, 3.1)):
        beam(n, (x * 0.9, 2.05, z * 0.85), (x, 0.05, z), M["trim_brown"], 0.02)
    beam(n, (-1.76, 0.88, -1.98), (-1.76, 1.6, -1.98), ST, 0.05)
    beam(n, (-1.76, 1.6, -1.98), (-1.76, 1.75, -1.5), ST, 0.035)
    beam(n, (-1.76, 1.45, -2.05), (-1.76, 1.3, -2.6), ST, 0.03)
    for i in range(7):
        box(n, 1.4 + (i % 4) * 0.62 - (0.31 if i >= 4 else 0), 1.98 + (i % 4) * 0.62 - (0.31 if i >= 4 else 0),
            0.25 * (i >= 4), 0.25 * (i >= 4) + 0.26, -2.3, -1.85, CV)
    f = md.far
    box(f, -3.3, -0.2, 0, 0.88, -2.9, -1.07, M["drum_red"])
    box(f, -3.2, 0.2, 0, 0.82, 1.1, 1.8, M["drum_olive"])
    p = Mesh()
    prism(p, [(-3.35, 2.05), (2.35, 2.05), (-0.5, 2.83)], -3.9, 0.9, CV, CV, bottom=True)
    put(f, p, rot(ry=-90))
    md.cols += [col_box(-3.9, 0.9, 0, 2.85, -3.35, 2.35), col_box(1.4, 3.9, 0, 0.55, -2.3, -1.85)]
    W = md.wreck
    A.scorch(W, (-4.0, 3.0, -3.5, 2.5), s=1.7)
    for j, z in enumerate((-2.6, -1.98, -1.36)):
        for i in range(5):
            if rng.uniform() < 0.45:
                drum(W, -3.0 + i * 0.62, z, CH, tops=[rng.uniform(0.2, 0.75) for _ in range(8)])
    for i in range(6):
        d = Mesh()
        drum(d, 0, 0, CH if i % 2 else paints[i % 3], tops=[rng.uniform(0.4, 0.88) for _ in range(8)])
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(3.5, 7.0)
        put(W, A.lay(d, rot(rx=90, ry=math.degrees(a)), (r * math.cos(a) - 1.0, 0, r * math.sin(a) - 0.5), sink=0.05))
    for x in (-3.6, 0.6):
        beam(W, (x, 0, -3.1), (x + rng.uniform(-0.3, 0.3), rng.uniform(0.6, 1.8), -3.1), CH, 0.1)
    A.heap(W, CH, -1.5, 1.2, 1.6, 0.6, rng)
    slab(W, CV, 2.2, 1.6, rot(10, 30, 6), (-2.0, 0.35, 0.8), t=0.03)
    md.debris += scatter(rng, (-3.5, 1.0, -3.0, 2.0), [TM, CH, M["drum_red"]], 5, big=0.5)
    A.far_plate(md, (-3.5, 1.0, -3.0, 2.0), 0.5)
    md.wreck_cols.append(col_box(-3.5, 1.0, 0, 0.8, -3.0, 2.0))
    return md


def lookout():
    """A log lookout tower: four legs battered from 3.2 m to 2 m square up to a railed platform 8 m
    up under a brush-covered roof, ties and braces, a ladder up the front."""
    rng = seeded("lookout")
    md = Model()
    n = md.near
    H, b0, b1 = 8.0, 1.6, 1.0

    def leg(sx, sz, y):
        b = b0 + (b1 - b0) * y / H
        return (sx * b, y, sz * b)
    for sx in (-1, 1):
        for sz in (-1, 1):
            log(n, leg(sx, sz, 0), leg(sx, sz, H), 0.14, n=6, r1=0.11)
    for y0, y1 in ((0.3, 2.8), (2.8, 5.4), (5.4, H)):
        for sx, sz, tx, tz in ((-1, -1, 1, -1), (1, -1, 1, 1), (1, 1, -1, 1), (-1, 1, -1, -1)):
            beam(n, leg(sx, sz, y1), leg(tx, tz, y1), TM, 0.12)
        for sz in (-1, 1):
            beam(n, leg(-1, sz, y0), leg(1, sz, y1), TM, 0.08)
        for sx in (-1, 1):
            beam(n, leg(sx, -1, y0), leg(sx, 1, y1), TM, 0.08)
    box(n, -1.6, 1.6, H, H + 0.15, -1.6, 1.6, TM, bottom=True)
    for (a, b) in (((-1.5, -1.5), (1.5, -1.5)), ((1.5, -1.5), (1.5, 1.5)), ((-1.5, -1.5), (-1.5, 1.5))):
        railing(n, (a[0], H + 0.15, a[1]), (b[0], H + 0.15, b[1]), 1.0, TM, gap=0.75)
    railing(n, (0.2, H + 0.15, 1.5), (1.5, H + 0.15, 1.5), 1.0, TM, gap=0.75)
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(n, (sx * 1.5, H + 0.15, sz * 1.5), (sx * 1.5, H + 2.2, sz * 1.5), TM, 0.09)
    rf = [(-1.9, H + 2.4, -1.9), (1.9, H + 2.4, -1.9), (1.9, H + 2.1, 1.9), (-1.9, H + 2.1, 1.9)]
    poly(n, rf, TIN, (0, 1, 0.08))
    poly(n, [(p[0], p[1] - 0.05, p[2]) for p in rf], TM, (0, -1, -0.08))
    A.heap(n, BRUSH, 0.0, 0.0, 2.0, H + 3.0, rng, y=H + 2.3)
    for x in (-0.55, -0.05):
        beam(n, (x, 0, 2.4), (x, H + 0.15, 1.55), TM, 0.08)
    for i in range(14):
        y = 0.4 + i * 0.55
        z = 2.4 - (2.4 - 1.55) * y / (H + 0.15)
        beam(n, (-0.55, y, z), (-0.05, y, z), TM, 0.05)
    f = md.far
    # Four legs and the cab, so the far tower stays a lattice and not a solid shaft.
    for sx in (-1, 1):
        for sz in (-1, 1):
            log(f, leg(sx, sz, 0), leg(sx, sz, H), 0.18, k=TM, end=TM, n=4)
    box(f, -1.6, 1.6, H, H + 1.1, -1.6, 1.6, TM)
    poly(f, rf, TIN, (0, 1, 0.08))
    md.cols.append(col_box(-1.9, 1.9, 0, H + 2.5, -1.9, 2.5))
    W = md.wreck
    A.scorch(W, (-2.0, 2.0, -2.0, 2.0), s=2.2)
    for sx in (-1, 1):
        for sz in (-1, 1):
            log(W, leg(sx, sz, 0), (sx * b0, rng.uniform(0.6, 2.4), sz * b0), 0.14, k=CH, end=CH, n=6)
    p = Mesh()
    box(p, -1.6, 1.6, 0, 0.15, -1.6, 1.6, CH, bottom=True)
    railing(p, (-1.5, 0.15, -1.5), (1.5, 0.15, -1.5), 1.0, CH, gap=1.0)
    put(W, A.lay(p, rot(rx=-22, rz=9), (1.2, 0, 3.6), sink=0.1))
    for i in range(4):
        log(W, (rng.uniform(-2, 2), 0.15, rng.uniform(-2, 2)), (rng.uniform(-5, 5), 0.15, rng.uniform(-5, 5)), 0.13, k=CH, end=CH, n=6)
    slab(W, TIN, 3.8, 3.8, rot(14, 30, -8), (-2.2, 0.6, -1.8), t=0.04)
    md.debris += scatter(rng, (-1.6, 1.6, -1.6, 1.6), [TM, CH], 4, big=0.6)
    A.far_plate(md, (-2.0, 2.0, -2.0, 4.5), 0.6)
    md.wreck_cols.append(col_box(-2.0, 2.0, 0, 1.2, -2.0, 4.5))
    return md


def radio_mast():
    """The hideout's wireless: a spliced timber mast 20 m tall with its crossarm and insulators, guyed
    three ways at two heights, the aerial run down to a tar-paper hut with a stovepipe, and a small
    charging engine beside it."""
    rng = seeded("radio_mast")
    md = Model()
    n = md.near
    A.frustum(n, 0, 0, 0.2, 0.16, 0, 12.0, 8, BA)
    A.frustum(n, 0, 0, 0.15, 0.1, 10.8, 20.0, 8, BA, top=TM)
    for y in (10.9, 11.9):
        A.frustum(n, 0, 0, 0.21, 0.21, y, y + 0.08, 8, ST)
    beam(n, (-1.3, 19.4, 0), (1.3, 19.4, 0), TM, 0.12)
    for x in (-1.15, 1.15):
        cylinder(n, x, 0, 0.05, 19.46, 19.7, 6, M["crock"], top=M["crock"])
    hx0, hx1, hz0, hz1 = 5.0, 8.2, 0.6, 3.2
    for a in (90, 210, 330):
        r = math.radians(a)
        for y, d in ((17.5, 9.0), (9.0, 6.5)):
            beam(n, (0, y, 0), (d * math.cos(r), 0.1, d * math.sin(r)), ST, 0.018)
        box(n, 9.0 * math.cos(r) - 0.12, 9.0 * math.cos(r) + 0.12, 0, 0.35, 9.0 * math.sin(r) - 0.12, 9.0 * math.sin(r) + 0.12, TM)
    beam(n, (1.15, 19.45, 0), (hx0 + 0.4, 3.2, 1.6), ST, 0.012)
    WALL, TP = GREY, M["tarpaper"]
    Eh, El = 2.7, 2.2
    poly(n, [(hx0, 0, hz1), (hx1, 0, hz1), (hx1, El, hz1), (hx0, Eh, hz1)], WALL, (0, 0, 1))
    poly(n, [(hx0, 0, hz0), (hx1, 0, hz0), (hx1, El, hz0), (hx0, Eh, hz0)], WALL, (0, 0, -1))
    poly(n, [(hx0, 0, hz0), (hx0, 0, hz1), (hx0, Eh, hz1), (hx0, Eh, hz0)], WALL, (-1, 0, 0))
    poly(n, [(hx1, 0, hz0), (hx1, 0, hz1), (hx1, El, hz1), (hx1, El, hz0)], WALL, (1, 0, 0))
    rf = [(hx0 - 0.3, Eh + 0.1, hz0 - 0.3), (hx1 + 0.3, El - 0.1, hz0 - 0.3), (hx1 + 0.3, El - 0.1, hz1 + 0.3), (hx0 - 0.3, Eh + 0.1, hz1 + 0.3)]
    poly(n, rf, TP, (0.16, 1, 0))
    poly(n, [(p[0], p[1] - 0.06, p[2]) for p in rf], TM, (-0.16, -1, 0))
    door(n, ((hx0 + hx1) / 2, 0.05, hz1), (0, 0, 1), 0.8, 1.9, WALL, TM)
    window(n, (hx0, 1.6, (hz0 + hz1) / 2), (-1, 0, 0), 0.6, 0.5, TM, GL, panes=(2, 1))
    cylinder(n, hx1 - 0.6, hz0 + 0.6, 0.07, El - 0.3, El + 0.9, 6, ST, top=ST)
    box(n, hx1 + 0.3, hx1 + 1.3, 0, 0.7, hz0 + 0.3, hz0 + 1.1, M["drum_olive"])
    beam(n, (hx1 + 1.1, 0.7, hz0 + 0.5), (hx1 + 1.1, 1.3, hz0 + 0.5), ST, 0.04)
    gaps(n, (hx0, 0, hz1), (hx1, 0, hz1), (0, 0, 1), 0.1, El - 0.1, rng, share=0.2, missing=1)
    f = md.far
    A.frustum(f, 0, 0, 0.3, 0.18, 0, 20.0, 4, BA, top=BA)
    box(f, hx0, hx1, 0, El, hz0, hz1, WALL)
    md.cols += [col_cyl(0, 0, 0.3, 0, 20.0, n=6), col_box(hx0, hx1, 0, Eh + 0.1, hz0, hz1), col_box(-1.3, 1.3, 19.2, 19.7, -0.15, 0.15)]
    W = md.wreck
    A.frustum(W, 0, 0, 0.2, 0.19, 0, 3.6, 8, CH, tops=[3.6 - rng.uniform(0, 0.8) for _ in range(8)])
    top = Mesh()
    A.frustum(top, 0, 0, 0.19, 0.1, 0, 16.0, 8, CH, top=CH)
    put(W, A.lay(top, rot(rz=-90, ry=-120), (0.4, 0, 0.3), sink=0.05))
    for a in (90, 210, 330):
        r = math.radians(a)
        beam(W, (0, 3.2, 0), (9.0 * math.cos(r), 0.05, 9.0 * math.sin(r)), ST, 0.018)
    burnt = Model()
    burnt_timber(burnt, (hx0, hx1, hz0, hz1), El, WALL, TP, rng)
    W.faces += burnt.wreck.faces
    md.wreck_far.faces += burnt.wreck_far.faces
    md.wreck_cols += burnt.wreck_cols
    md.debris += burnt.debris
    box(W, hx1 + 0.3, hx1 + 1.3, 0, 0.6, hz0 + 0.3, hz0 + 1.1, CH)
    A.scorch(W, (-1.5, 1.5, -1.5, 1.5), s=1.4)
    md.wreck_cols.append(col_cyl(0, 0, 0.3, 0, 3.6, n=6))
    box(md.wreck_far, -0.25, 0.25, 0, 3.6, -0.25, 0.25, CH)
    return md


# ---- the table: (file, builder, label, standing atlas size, wreck atlas size or 0 for a variant)

MODELS = [
    ("farmhouse", lambda: farmhouse("farmhouse"), "Stone farmhouse (fieldstone, slate)", 1024, 512),
    ("farmhouse_2", lambda: farmhouse("farmhouse_2"), "Stone farmhouse 2 (tan stone, tin)", 1024, 0),
    ("bank_barn", bank_barn, "Bank barn, level, with its ramp", 2048, 512),
    ("springhouse", springhouse, "Springhouse", 512, 256),
    ("corn_crib", corn_crib, "Corn crib", 512, 256),
    ("silo", silo, "Stave silo", 512, 256),
    ("chicken_house", chicken_house, "Chicken house", 512, 256),
    ("wagon_shed", wagon_shed, "Wagon shed and hay wagon", 1024, 256),
    ("pump_trough", pump_trough, "Pump and trough", 256, 128),
    ("fence_split", fence_split, "Worm fence, 24 m", 256, 128),
    ("fence_wire", fence_wire, "Post-and-wire fence and gate, 24 m", 256, 128),
    ("sawmill", sawmill, "Sawmill, boiler house and stack", 1024, 512),
    ("log_deck", log_deck, "Log deck", 512, 256),
    ("lumber_stacks", lumber_stacks, "Lumber stacks", 512, 256),
    ("bunkhouse", bunkhouse, "Bunkhouse", 1024, 256),
    ("cookhouse", cookhouse, "Cookhouse", 1024, 256),
    ("camp_stable", camp_stable, "Camp stable", 512, 256),
    ("log_loader", log_loader, "A-frame log loader and engine", 512, 256),
    ("log_car", log_car, "Log car", 512, 256),
    ("tipple_ruin", tipple_ruin, "Collapsed tipple (dead mine)", 1024, 512),
    ("mine_portal", mine_portal, "Boarded mine portal in its hillside", 512, 256),
    ("still", still, "Moonshine still and lean-to", 512, 256),
    ("plane_shelter", plane_shelter, "Camouflaged plane shelter", 1024, 512),
    ("fuel_dump", fuel_dump, "Fuel dump", 512, 256),
    ("lookout", lookout, "Lookout tower", 512, 256),
    ("radio_mast", radio_mast, "Radio mast and hut", 512, 256),
]

# The models whose windows light at dusk and night: the farmhouses and the camp's living quarters.
LIT = ("farmhouse", "farmhouse_2", "bunkhouse", "cookhouse")

STAINED = ("fieldstone", "tanstone", "dressed", "limewash", "brick", "concrete")


def rings(size=256, seed=11):
    """A sawn log end: pale wood in growth rings round a darker heart, a check or two, the bark's
    rim; linear light, row 0 at the bottom, spanning the face's square."""
    rng = np.random.default_rng(seed)
    yy, xx = np.meshgrid(np.linspace(-1, 1, size), np.linspace(-1, 1, size), indexing="ij")
    r = np.hypot(xx, yy)
    a = np.arctan2(yy, xx)
    wob = r + 0.025 * np.sin(5 * a + 1.3) + 0.015 * np.sin(11 * a)
    ring = 0.5 + 0.5 * np.sin(wob * 70.0)
    base = np.array((0.36, 0.25, 0.14)) * (0.85 + 0.15 * ring)[:, :, None]
    heart = np.clip(1.0 - r / 0.55, 0, 1)[:, :, None]
    col = base * (1 - 0.25 * heart)
    for c in rng.uniform(0, 2 * math.pi, 2):
        crack = (np.abs(np.angle(np.exp(1j * (a - c)))) < 0.025) & (r < 0.8)
        col[crack] *= 0.4
    rim = (r > 0.88)[:, :, None]
    col = np.where(rim, np.array((0.09, 0.07, 0.05)), col)
    return col


def stack(size=256, seed=5):
    """The ends of split stove wood in a stack: rings of varied size packed with dark gaps; linear."""
    rng = np.random.default_rng(seed)
    col = np.ones((size, size, 3)) * np.array((0.035, 0.03, 0.025))
    end = rings(48, seed=3)
    for gy in range(0, size, 26):
        for gx in range(0, size, 26):
            d = int(rng.integers(18, 27))
            y0, x0 = gy + int(rng.integers(0, 27 - d + 1)), gx + int(rng.integers(0, 27 - d + 1))
            tile = end[np.linspace(0, 47, d).astype(int)][:, np.linspace(0, 47, d).astype(int)]
            yy, xx = np.meshgrid(np.linspace(-1, 1, d), np.linspace(-1, 1, d), indexing="ij")
            mask = (np.hypot(xx, yy) < 1.0)[:, :, None]
            ys, xs = slice(y0, min(y0 + d, size)), slice(x0, min(x0 + d, size))
            h, w = ys.stop - ys.start, xs.stop - xs.start
            col[ys, xs] = np.where(mask[:h, :w], tile[:h, :w] * rng.uniform(0.85, 1.15), col[ys, xs])
    return col


def photos(folder):
    """Each material's colour (linear) and normal, as coal_town.photos, with the drawn log ends."""
    import model_bake as B
    out, by = [], {}
    for stem, asset, tile, tint, paint, cover in MATS:
        if isinstance(asset, tuple):
            under = by[asset[0]]
            colour = A.lettering(under.colour, asset[1])
            normal = None if under.normal is None else under.normal[:colour.shape[0], :colour.shape[1]]
            out.append(B.Photo(stem, colour, normal, tile))
        elif asset is None:
            out.append(B.Photo(stem, np.ones((8, 8, 3)) * np.array(tint), None, tile))
        elif asset == "GEN:rings":
            out.append(B.Photo(stem, rings(), None, tile))
        elif asset == "GEN:stack":
            out.append(B.Photo(stem, stack(), None, tile))
        else:
            base = os.path.join(folder, asset)
            colour = B.repaint(B.load_photo(os.path.join(base, "diff_1k.jpg")), tint, paint, cover)
            normal = B.load_photo(os.path.join(base, "nor_gl_1k.jpg"))
            out.append(B.Photo(stem, colour, normal, tile))
        by[stem] = out[-1]
    return out


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.join(HERE, "models"))
    p.add_argument("--only", nargs="*", help="model names to write")
    p.add_argument("--render", help="folder for the contact-sheet cells (a farms/ folder is made in it)")
    p.add_argument("--data-root", default=os.environ.get("CSVM_DATA_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(HERE))))
    p.add_argument("--photos", help="the Poly Haven downloads (MATERIALS.md); default <data-root>/.scratchKeep/appalachia-brief/e11/polyhaven")
    p.add_argument("--chapter")
    p.add_argument("--panes", action="store_true", help="write only the lit models' <model>.panes.json, with no bake")
    return p.parse_args(argv)


def main():
    import model_bake as B
    import setpieces as S
    K.configure([t for _, _, t, *_ in MATS], CH)
    args = parse_args()
    if args.panes:
        for name, build, *_ in MODELS:
            if name in LIT and (not args.only or name in args.only):
                print("FARMS %s: %d window(s)" % (name, K.write_panes(os.path.join(args.out, name + ".panes.json"), build().near, {GL: [(0, 0, 1, 1)]})))
        return
    folder = args.photos or os.path.join(args.data_root, ".scratchKeep", "appalachia-brief", "e11", "polyhaven")
    if not os.path.isdir(folder):
        raise SystemExit("no Poly Haven downloads at %s (MATERIALS.md says how to fetch them)" % folder)
    vb.reset_scene()
    os.makedirs(args.out, exist_ok=True)
    mats = [B.material(p) for p in photos(folder)]
    for (stem, *_), mat in zip(MATS, mats):
        if stem in STAINED:
            S.streaks(mat)
    col_mat = bpy.data.materials.new("collision")
    B.setup(ao_distance=3.5)
    built = {}
    for name, build, label, near_size, wreck_size in MODELS:
        if args.only and name not in args.only:
            continue
        md = build()
        objs = K.objects(md, mats, col_mat, wreck=wreck_size > 0)
        role = {o: o.name.split(".")[0] for o in objs}
        for o in objs:
            if "collision" not in role[o]:
                B.flip_uv0(o)
        pick = {r: [o for o in objs if role[o] == r or (r == "debris" and role[o].startswith("debris"))]
                for r in ("near0", "far", "wreck_near0", "wreck_far", "debris")}
        everything = list(bpy.context.scene.objects)
        B.bake(name, [pick["near0"], pick["far"]], near_size, args.out, everything, A.look, shrink=pick["far"])
        if wreck_size:
            B.bake(name + "_wreck", [pick["wreck_near0"] + pick["debris"], pick["wreck_far"]], wreck_size,
                   args.out, everything, A.look, normal=False, shrink=pick["wreck_far"])
        if name == "sawmill":
            # The stack's mouth for a smoke effect: an empty, (x, -z, y) in Blender's frame.
            mark = bpy.data.objects.new("smoke0", None)
            mark.location = (SAW_STACK[0], -SAW_STACK[2], SAW_STACK[1])
            bpy.context.scene.collection.objects.link(mark)
            objs.append(mark)
            role[mark] = "smoke0"
        for o in objs:
            o.name = role[o]
        path = cb.export(objs, args.out, "", name, image_format="NONE")
        print("FARMS %s: near0 %d, far %d, collision %d hull(s)%s; %s (%d bytes)" % (
            name, md.near.triangles(), md.far.triangles(), len(md.cols),
            "" if not wreck_size else "; wreck_near0 %d, wreck_far %d, debris %d piece(s) %d, wreck_collision %d" % (
                md.wreck.triangles(), md.wreck_far.triangles(), len(md.debris),
                sum(d.triangles() for d in md.debris), len(md.wreck_cols)),
            path, os.path.getsize(path)))
        for o in objs:
            o.name = name + "|" + role[o]
        built[name] = objs
    if args.render:
        import farms_render
        farms_render.render_all(built, os.path.join(args.render, "farms"), mats,
                                {"farmstead": FARMSTEAD, "lumber_camp": CAMP, "hideout": HIDEOUT}, HIDEOUT_TENTS)


if __name__ == "__main__":
    main()
