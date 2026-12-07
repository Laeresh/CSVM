"""The ridge-and-valley biome's career sortie models (#470): a flak battery of our own and the parts of
a supply dump, 1930s Appalachian, on farms.py's blocks and photo bake.

The battery is a gun pit ringed with sandbags, an anti-aircraft gun on a pedestal mount and an
ammunition stack beside it. Its file binds a chapter AA gun's gunner (ai.zrd's MSG_TUR_AAA, PARTS
turret, gun, firepoint): near0 holds the still parts, turret0 the mount that turns about the pedestal,
gun0 the cradle and barrel that elevate about the trunnions, the barrel along -Z at no elevation. The
empties turret, gun and firepoint mark the traverse pivot, the trunnions and the muzzle;
GeneratedModels' rig holds the same points (BATTERY_RIG).

The dump parts stand in for the Plains' set in SupplyDump's layout: dump_stack for crate_stack (the
counted stack), dump_tarp for tent_wall and dump_drums for tent_bell. Each footprint is the part's it
replaces, so the layout keeps its spacing.

Run headless through scripts/MakeVegetationModel.ps1 -Folder appalachia_models -Species sortie
-NoRender. Writes models/<model>.glb.bin with ap_<model>.jpg.bin, _n and _wreck as farms.py does.
Frames, metres, Y up, the front facing +Z, the origin at the foot's middle.
"""

import math
import os
import sys
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "model_kit"))
sys.path.insert(0, HERE)
import appalachia as A  # noqa: E402
import farms as F  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import V, Model, Mesh, beam, box, col_box, cylinder, moved, poly, put, rot  # noqa: E402

cb = K.cb
bpy = cb.bpy
vb = cb.vb
UP = np.array((0.0, 1.0, 0.0))

MATS = F.MATS + [
    ("burlap", "dirty_concrete", 2.0, (1.0, 1.0, 1.0), (0.47, 0.41, 0.29), 0.86),
    ("burlap_dark", "dirty_concrete", 2.0, (1.0, 1.0, 1.0), (0.36, 0.32, 0.23), 0.86),
    ("rope", None, 1.0, (0.42, 0.36, 0.25), None, 0.0),
    ("gun_olive", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.27, 0.29, 0.21), 0.9),
    ("crate_olive", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.33, 0.34, 0.24), 0.85),
    ("brass", None, 1.0, (0.60, 0.45, 0.20), None, 0.0),
    ("stencil", None, 1.0, (0.80, 0.78, 0.70), None, 0.0),
]
M = {name: i for i, (name, *_) in enumerate(MATS)}
CH = M["char"]
K.configure([t for _, _, t, *_ in MATS], CH)
BD, RO = M["burlap_dark"], M["rope"]
BU, GO, CO, BR, TM, ST, SH, EA = M["burlap"], M["gun_olive"], M["crate_olive"], M["brass"], M["timber"], M["steel"], M["shade"], M["earth"]
LU, CV = M["lumber"], M["canvas"]

# The gunner's binding: the traverse pivot, the trunnions and the muzzle in the battery's frame.
# GeneratedModels' rig for flak_pit holds the same three points.
BATTERY_RIG = {"turret": (0.0, 0.9, 0.0), "gun": (0.0, 1.75, 0.0), "firepoint": (0.0, 1.75, -4.05)}

# The pit's sandbag ring: its inner radius, the courses and each bag's size; the entrance faces +Z.
RING_IN, COURSE, BAG_L, BAG_W = 3.05, 0.175, 0.62, 0.42
COURSES, GAP_DEG = 6, 13.0


def seeded(name):
    return np.random.default_rng(zlib.crc32(("sortie:" + name).encode()))


def bag(m, c, a, rng, k=BU, sink=0.0):
    """One sandbag lying along the tangent at angle a, its middle at c."""
    b = Mesh()
    lw, ww, hh = BAG_L * rng.uniform(0.94, 1.04) / 2, BAG_W / 2, COURSE * rng.uniform(0.92, 1.05)
    k = k if k != BU or rng.uniform() < 0.6 else BD
    # A filled sack's rounded section along its length, the tied ends drawn in.
    prof = [(-0.8 * ww, 0), (0.8 * ww, 0), (ww, 0.45 * hh), (0.5 * ww, hh + 0.02), (-0.5 * ww, hh + 0.02), (-ww, 0.45 * hh)]

    def ex(x, y):
        return (x * 0.55, hh * 0.45 + (y - hh * 0.45) * 0.6)
    s = Mesh()
    K.prism(s, prof, -lw * 0.86, lw * 0.86, k, k, ends=(False, False))
    for z0, z1 in ((-lw * 0.86, -lw), (lw * 0.86, lw)):
        for i in range(len(prof)):
            (ax, ay), (bx, by) = prof[i], prof[(i + 1) % len(prof)]
            (cx_, cy_), (dx_, dy_) = ex(bx, by), ex(ax, ay)
            poly(s, [(ax, ay, z0), (bx, by, z0), (cx_, cy_, z1), (dx_, dy_, z1)], k, (0, 0, z1))
        poly(s, [(*ex(x, y), z1) for x, y in prof], k, (0, 0, z1))
    put(b, s, rot(ry=90))
    # Filled by hand and thrown on: each settles out of line, slumped and tipped.
    j = rng.uniform(-0.05, 0.05)
    return put(m, b, rot(rx=rng.uniform(-6, 6), ry=-(math.degrees(a) + 90.0) + rng.uniform(-9, 9), rz=rng.uniform(-4, 4)),
               (c[0] + j * math.cos(a), c[1] - sink + rng.uniform(-0.02, 0.0), c[2] + j * math.sin(a)))


def in_gap(a, gap=GAP_DEG):
    return abs(math.degrees(math.atan2(math.sin(a - math.pi / 2), math.cos(a - math.pi / 2)))) < gap


def ring(m, rng, courses=COURSES, keep=1.0, gap=GAP_DEG):
    """The pit's wall: courses of bags one deep, the joints staggered."""
    for c in range(courses):
        for layer in (0,):
            r = RING_IN + BAG_W * (layer + 0.5)
            n = int(2 * math.pi * r / BAG_L)
            for i in range(n):
                a = 2 * math.pi * (i + 0.5 * (c % 2)) / n
                if in_gap(a, gap) or rng.uniform() > keep:
                    continue
                bag(m, (r * math.cos(a), c * COURSE, r * math.sin(a)), a, rng)


def shell(m, x, y, z, k=BR, lying=False):
    """A fixed round of about three inches: the brass case and the olive projectile."""
    s = Mesh()
    A.frustum(s, 0, 0, 0.045, 0.045, 0, 0.46, 6, k)
    A.frustum(s, 0, 0, 0.042, 0.012, 0.46, 0.68, 6, GO, top=GO)
    put(m, s, rot(rx=90) if lying else None, (x, y, z))


def ammo_box(m, c, ry, k=CO, lid=None, w=0.85, d=0.42, h=0.34):
    """A wooden ammunition box with its end battens and a stencilled band."""
    b = Mesh()
    box(b, -w / 2, w / 2, 0, h, -d / 2, d / 2, k, top=True)
    for x in (-w / 2 + 0.04, w / 2 - 0.04):
        box(b, x - 0.03, x + 0.03, 0.02, h + 0.012, -d / 2 - 0.012, d / 2 + 0.012, k if lid is None else lid)
    K.patch(b, M["stencil"], (0, h * 0.55, d / 2), (0, 0, 1), w * 0.45, h * 0.18, lift=0.004)
    # The lid's lip and a rope handle on each end.
    box(b, -w / 2 - 0.008, w / 2 + 0.008, h - 0.05, h - 0.02, -d / 2 - 0.008, d / 2 + 0.008, k if lid is None else lid, top=False)
    for s in (-1, 1):
        beam(b, (s * (w / 2 + 0.02), h * 0.62, -d * 0.22), (s * (w / 2 + 0.05), h * 0.5, 0), RO, 0.025)
        beam(b, (s * (w / 2 + 0.05), h * 0.5, 0), (s * (w / 2 + 0.02), h * 0.62, d * 0.22), RO, 0.025)
    return put(m, b, rot(ry=ry), c)


def drape(m, x0, x1, z0, z1, top, rng, k=CV, hang=0.55, n=4):
    """A canvas sheet thrown over a stack: a sagging top and skirts falling a ragged way down each side."""
    xs, zs = np.linspace(x0, x1, n + 1), np.linspace(z0, z1, n + 1)
    lift = [[top + (0.0 if i in (0, n) or j in (0, n) else rng.uniform(-0.05, 0.01)) for j in range(n + 1)] for i in range(n + 1)]
    for i in range(n):
        for j in range(n):
            poly(m, [(xs[i], lift[i][j], zs[j]), (xs[i + 1], lift[i + 1][j], zs[j]), (xs[i + 1], lift[i + 1][j + 1], zs[j + 1]),
                     (xs[i], lift[i][j + 1], zs[j + 1])], k, UP)
    edges = [[(x, z0) for x in xs], [(x1, z) for z in zs], [(x, z1) for x in xs[::-1]], [(x0, z) for z in zs[::-1]]]
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    for e in edges:
        for (ax, az), (bx, bz) in zip(e, e[1:]):
            out = np.array(((ax + bx) / 2 - cx, 0.0, (az + bz) / 2 - cz))
            out = out / max(np.linalg.norm(out), 1e-6)
            da, db = top * rng.uniform(hang * 0.6, hang), top * rng.uniform(hang * 0.6, hang)
            poly(m, [(ax, top, az), (bx, top, bz), (bx + out[0] * 0.07, top - db, bz + out[2] * 0.07),
                     (ax + out[0] * 0.07, top - da, az + out[2] * 0.07)], k, (out[0], 0.15, out[2]))


def gun_mount():
    """The traverse: the pedestal's turntable, two trunnion brackets, the layers' seats and handwheels
    and a fuze setter, all turning about the pedestal's axis (turret0)."""
    t = Mesh()
    ty = BATTERY_RIG["turret"][1]
    py = BATTERY_RIG["gun"][1]
    A.frustum(t, 0, 0, 0.78, 0.74, ty, ty + 0.12, 12, GO, top=GO)
    for s in (-1, 1):
        x = s * 0.34
        prof = [(-0.55, ty + 0.12), (0.55, ty + 0.12), (0.22, py + 0.16), (-0.22, py + 0.16)]
        p = Mesh()
        for i in range(len(prof)):
            (az, ay), (bz, by) = prof[i], prof[(i + 1) % len(prof)]
            poly(p, [(x - 0.035, ay, az), (x - 0.035, by, bz), (x + 0.035, by, bz), (x + 0.035, ay, az)], GO,
                 (0, (az - bz), (by - ay)))
        for xs in (x - 0.035, x + 0.035):
            poly(p, [(xs, y, z) for z, y in prof], GO, (s if xs * s > abs(x) else -s, 0, 0))
        put(t, p)
        # The trunnion's bearing cap.
        cap = Mesh()
        A.frustum(cap, 0, 0, 0.11, 0.11, 0, 0.1, 8, GO, top=GO)
        put(t, cap, rot(rz=-90 * s), (s * 0.37, py, 0))
        # The layer's seat on its arm, and his handwheel.
        beam(t, (s * 0.45, ty + 0.2, 0.25), (s * 0.95, ty + 0.35, 0.45), GO, 0.07)
        box(t, s * 0.95 - 0.18, s * 0.95 + 0.18, ty + 0.35, ty + 0.4, 0.3, 0.62, GO)
        box(t, s * 0.95 - 0.18, s * 0.95 + 0.18, ty + 0.4, ty + 0.75, 0.6, 0.64, GO)
        w = Mesh()
        K.spoked(w, (0, 0, 0), 0.2, ST, n=10, spokes=4, t=0.03)
        put(t, w, rot(ry=90), (s * 0.52, ty + 0.75, 0.35))
    # The equilibrators: spring cases from the brackets' feet up to the cradle's rear.
    for s in (-1, 1):
        beam(t, (s * 0.25, ty + 0.2, 0.5), (s * 0.25, py + 0.05, 0.62), GO, 0.09)
    # The sight arm on the right bracket and its telescope.
    box(t, 0.4, 0.46, py - 0.1, py + 0.22, -0.12, 0.12, GO)
    tel = Mesh()
    A.frustum(tel, 0, 0, 0.045, 0.045, 0, 0.75, 8, ST, top=SH)
    put(t, tel, rot(rx=-90), (0.52, py + 0.26, 0.25))
    # The fuze setter on the left front.
    box(t, -0.62, -0.42, ty + 0.12, ty + 0.62, -0.62, -0.38, GO)
    A.frustum(t, -0.52, -0.5, 0.06, 0.06, ty + 0.62, ty + 0.72, 6, ST, top=ST)
    return t


def gun_barrel():
    """The cradle, the recoil cylinders, the breech and the barrel along -Z from the trunnions (gun0)."""
    g = Mesh()
    py = BATTERY_RIG["gun"][1]
    box(g, -0.24, 0.24, py - 0.2, py + 0.16, -1.5, 0.75, GO, bottom=True)
    for x in (-0.31, 0.31):
        pin = Mesh()
        A.frustum(pin, 0, 0, 0.075, 0.075, 0, 0.1, 8, ST, top=ST)
        put(g, pin, rot(rz=90 if x > 0 else -90), (x - (0.05 if x > 0 else -0.05), py, 0))

    def tube(r0, r1, z0, z1, y, k, n=10, cap=None):
        s = Mesh()
        A.frustum(s, 0, 0, r0, r1, 0, z1 - z0, n, k, top=cap)
        put(g, s, rot(rx=-90), (0, y, -z0))
    tube(0.12, 0.1, -0.4, 0.0, py + 0.26, GO, cap=GO)
    tube(0.075, 0.075, 0.0, 1.9, py + 0.26, GO, cap=GO)
    tube(0.06, 0.06, 0.2, 1.6, py - 0.25, GO, n=8, cap=GO)
    tube(0.11, 0.1, 1.5, 1.9, py, GO, n=12)
    tube(0.085, 0.07, 1.9, 4.0, py, GO, n=12)
    tube(0.085, 0.085, 3.92, 4.05, py, ST, n=12, cap=SH)
    # The jacket's bands and the cradle's elevating arc under it.
    for z in (2.2, 2.9):
        tube(0.092, 0.092, z, z + 0.06, py, ST, n=12)
    arc = Mesh()
    K.prism(arc, [(-0.5, -0.05), (0.15, -0.05), (0.15, 0.05), (-0.5, 0.05)], -0.03, 0.03, ST, ST)
    put(g, arc, rot(ry=90, rx=20), (-0.27, py - 0.3, 0.2))
    box(g, -0.21, 0.21, py - 0.21, py + 0.21, 0.75, 1.25, ST, bottom=True)
    box(g, -0.04, 0.04, py - 0.1, py + 0.1, 1.25, 1.42, ST)
    box(g, 0.21, 0.27, py - 0.05, py + 0.05, 0.85, 1.15, ST)
    return g


def pit_floor(m, rng):
    """The pit's trodden earth and its duckboards round the pedestal."""
    n = 16
    pts = [(RING_IN * 1.02 * math.cos(2 * math.pi * i / n), 0.03, RING_IN * 1.02 * math.sin(2 * math.pi * i / n)) for i in range(n)]
    poly(m, pts, EA, UP)
    for z in np.arange(-2.4, 2.5, 0.45):
        half = math.sqrt(max(RING_IN ** 2 - z ** 2, 0.0)) - 0.25
        if half > 0.6 and abs(z) > 0.95:
            box(m, -half, half, 0.03, 0.09, z - 0.18, z + 0.18, TM)
    for x in (-1.4, 1.4):
        box(m, x - 0.06, x + 0.06, 0.03, 0.1, -2.2, 2.2, TM)


def pedestal(m):
    """The mount's pedestal and its four outriggers spiked to the floor."""
    ty = BATTERY_RIG["turret"][1]
    A.frustum(m, 0, 0, 0.62, 0.42, 0.0, ty - 0.15, 8, GO)
    A.frustum(m, 0, 0, 0.5, 0.5, ty - 0.15, ty, 12, ST, top=ST)
    for a in range(4):
        ang = math.radians(45 + 90 * a)
        beam(m, (0.4 * math.cos(ang), 0.12, 0.4 * math.sin(ang)), (2.0 * math.cos(ang), 0.1, 2.0 * math.sin(ang)), GO, 0.16)
        box(m, 2.0 * math.cos(ang) - 0.22, 2.0 * math.cos(ang) + 0.22, 0.03, 0.12, 2.0 * math.sin(ang) - 0.22, 2.0 * math.sin(ang) + 0.22, ST)


def ammo_stack(m, rng, x0=4.4):
    """The battery's ammunition outside the pit's east side: boxes on a timber skid, three high at the
    back, a canvas sheet thrown over the near end."""
    for z in (-1.15, 0.1):
        box(m, x0, x0 + 1.9, 0, 0.14, z - 0.08, z + 0.08, TM)
    for layer in range(3):
        for row in range(4 if layer < 2 else 3):
            for col in range(2):
                if layer == 2 and col == 1:
                    continue
                c = (x0 + 0.48 + col * 0.92, 0.14 + layer * 0.35, -1.25 + row * 0.47 + (0.2 if layer == 2 else 0))
                ammo_box(m, c, rng.uniform(-3, 3), CO if rng.uniform() < 0.7 else LU)
    # The canvas over the taller column.
    drape(m, x0 - 0.02, x0 + 0.96, -1.52, 0.44, 0.14 + 3 * 0.35 + 0.03, rng)


def flak_battery():
    """A sandbagged gun pit 8 m across with an anti-aircraft gun of about three inches on a pedestal
    mount, ready rounds and ammunition boxes inside, and the battery's ammunition stack outside to the
    east. It dies into a breached pit, the gun thrown off its mount and the boxes burnt."""
    rng = seeded("flak_battery")
    md = Model()
    n = md.near
    ring(n, rng)
    pit_floor(n, rng)
    pedestal(n)
    # Ready rounds in a rack and boxes against the wall, inside the pit.
    for i in range(10):
        a = math.radians(205 + i * 3.2)
        shell(n, 2.6 * math.cos(a), 0.09, 2.6 * math.sin(a))
    box(n, -2.85, -2.1, 0.09, 0.14, -1.35, -0.85, TM)
    for i, (x, z) in enumerate(((2.25, -1.4), (2.45, -0.9), (2.35, 1.3))):
        ammo_box(n, (x, 0.03, z), 90 + rng.uniform(-8, 8))
    ammo_box(n, (2.3, 0.37, -1.15), 92)
    ammo_stack(n, rng)
    md.turret = gun_mount()
    md.gun = gun_barrel()

    f = md.far
    A.frustum(f, 0, 0, RING_IN + 1.1 * BAG_W, RING_IN + 0.9 * BAG_W, 0, COURSES * COURSE, 10, BU, top=None)
    A.frustum(f, 0, 0, RING_IN, RING_IN + 0.05, 0, COURSES * COURSE, 10, BU)
    poly(f, [(RING_IN * math.cos(2 * math.pi * i / 10), COURSES * COURSE, RING_IN * math.sin(2 * math.pi * i / 10)) for i in range(10)], EA, UP)
    A.frustum(f, 0, 0, 0.6, 0.45, 0, BATTERY_RIG["gun"][1], 6, GO, top=GO)
    py = BATTERY_RIG["gun"][1]
    box(f, -0.1, 0.1, py - 0.1, py + 0.1, -4.0, 1.3, GO)
    box(f, 4.25, 5.35, 0, 1.22, -1.55, 0.45, CV)
    box(f, 5.35, 6.3, 0, 0.84, -1.5, 0.4, CO)

    seg = 8
    for i in range(seg):
        a = 2 * math.pi * (i + 0.5) / seg
        if in_gap(a, 25):
            continue
        r = RING_IN + BAG_W / 2
        w = 2 * math.pi * r / seg
        md.cols.append(col_box(-w / 2, w / 2, 0, COURSES * COURSE, -BAG_W / 2, BAG_W / 2,
                               rot(ry=-(math.degrees(a) + 90)), (r * math.cos(a), 0, r * math.sin(a))))
    md.cols.append(col_box(-0.6, 0.6, 0, BATTERY_RIG["turret"][1] + 0.1, -0.6, 0.6))
    md.cols.append(col_box(4.25, 6.3, 0, 1.2, -1.6, 0.5))

    W = md.wreck
    A.scorch(W, (-4.2, 4.2, -4.2, 4.2), s=1.3)
    A.scorch(W, (4.3, 6.4, -1.6, 1.6), s=1.4)
    ring(W, rng, courses=3, keep=0.75)
    for i in range(26):
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(4.2, 7.0)
        bag(W, (r * math.cos(a), 0.0, r * math.sin(a)), rng.uniform(0, 2 * math.pi), rng, sink=0.03)
    pit_floor(W, rng)
    W.faces = [(p, u, CH if rng.uniform() < 0.35 else k) for p, u, k in W.faces]
    base = Mesh()
    pedestal(base)
    put(W, A.charred(base, rng, 0.4), rot(rz=9, rx=-6), (0.1, -0.1, 0.0))
    mount = A.charred(gun_mount(), rng, 0.5)
    put(W, mount, rot(rz=-24, ry=30), (0.4, -0.5, 0.3))
    barrel = A.charred(gun_barrel(), rng, 0.45)
    put(W, A.lay(barrel, rot(ry=125, rz=4), (-1.1, 0, -0.6), sink=0.06))
    A.heap(W, CH, 5.3, 0.0, 1.0, 0.55, rng)
    for i in range(9):
        c = (rng.uniform(4.2, 7.2), 0.0, rng.uniform(-2.6, 2.6))
        b = Mesh()
        ammo_box(b, (0, 0, 0), 0, CH if rng.uniform() < 0.6 else CO)
        put(W, A.lay(b, rot(rng.uniform(-30, 30), rng.uniform(0, 360), rng.uniform(-60, 60)), c))
    for i in range(12):
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(1.0, 6.0)
        shell(W, r * math.cos(a), 0.05, r * math.sin(a), lying=True)
    for i in range(4):
        d = Mesh()
        ammo_box(d, (0, 0, 0), 0, CH if i % 2 else CO)
        md.debris.append(moved(d, rot(0, rng.uniform(0, 360), 90 if i % 2 else 0), (rng.uniform(-5, 6), 0.0, rng.uniform(-5, 5))))
    for i in range(3):
        d = Mesh()
        bag(d, (0, 0, 0), 0, rng)
        md.debris.append(moved(d, rot(0, rng.uniform(0, 360), 0), (rng.uniform(-6, 6), 0.0, rng.uniform(-6, 6))))
    A.far_plate(md, (-4.0, 4.0, -4.0, 4.0), 0.45)
    box(md.wreck_far, 4.5, 6.2, 0, 0.35, -1.4, 1.4, CH)
    md.wreck_cols += [col_box(-4.0, 4.0, 0, 0.5, -4.0, 4.0), col_box(4.3, 6.4, 0, 0.45, -1.6, 1.6)]
    return md


def dump_stack():
    """The dump's counted stack, the Plains crate_stack's place (5.0 m by 2.3 m): two timber pallets of
    ammunition and stores boxes, three and two high, a canvas sheet roped over one end."""
    rng = seeded("dump_stack")
    md = Model()
    n = md.near
    for cx in (-1.25, 1.25):
        for z in (-0.95, 0.0, 0.95):
            box(n, cx - 1.15, cx + 1.15, 0, 0.12, z - 0.07, z + 0.07, TM)
        for x in np.arange(cx - 1.12, cx + 1.13, 0.28):
            box(n, x - 0.1, x + 0.1, 0.12, 0.15, -1.1, 1.1, TM)
    for cx, layers in ((-1.25, 3), (1.25, 2)):
        for layer in range(layers):
            for row in range(5):
                for col in range(2):
                    if layer == 2 and (row in (0, 4) or rng.uniform() < 0.2):
                        continue
                    c = (cx - 0.5 + col * 1.0 + rng.uniform(-0.03, 0.03), 0.15 + layer * 0.37, -0.9 + row * 0.45)
                    k = CO if (layer + row + col) % 3 else LU
                    ammo_box(n, c, 90 + rng.uniform(-3, 3), k, w=0.42, d=0.95, h=0.37)
    # The sheet over the taller pallet, roped down at its corners.
    top = 0.15 + 3 * 0.37 + 0.04
    drape(n, -2.42, -0.08, -1.08, 1.08, top, rng, hang=0.6)
    for x in (-2.35, -0.15):
        for z in (-1.0, 1.0):
            beam(n, (x, top * 0.45, z * 1.08), (x + (0.3 if x < -1 else -0.3), 0.0, z * 1.5), RO, 0.02)
    f = md.far
    box(f, -2.45, -0.05, 0, top, -1.1, 1.1, CV)
    box(f, 0.05, 2.45, 0, 0.15 + 2 * 0.37, -1.1, 1.1, CO)
    md.cols += [col_box(-2.5, 0.0, 0, top, -1.15, 1.15), col_box(0.0, 2.45, 0, 0.9, -1.1, 1.1)]
    W = md.wreck
    A.scorch(W, (-2.5, 2.5, -1.2, 1.2), s=1.5)
    F.burnt_bits(md, (-2.4, 2.4, -1.1, 1.1), rng, [CO, LU, CH], h=0.6, heaps=2, debris=5)
    for i in range(10):
        c = (rng.uniform(-3.5, 3.5), 0.0, rng.uniform(-2.5, 2.5))
        b = Mesh()
        ammo_box(b, (0, 0, 0), 0, CH if rng.uniform() < 0.5 else CO, w=0.42, d=0.95, h=0.37)
        put(W, A.lay(b, rot(rng.uniform(-20, 20), rng.uniform(0, 360), rng.uniform(-40, 40)), c))
    K.slab(W, CV, 1.8, 1.4, rot(8, 25, 5), (-1.0, 0.35, 0.2), t=0.03)
    return md


def dump_tarp():
    """A tarpaulin shelter on a ridge pole and two pairs of shear legs, the tent_wall's place (4.4 m
    by 5.0 m), stores sacks and boxes under it, guy lines pegged out."""
    rng = seeded("dump_tarp")
    md = Model()
    n = md.near
    ridge, eave, hx, hz = 2.3, 0.7, 2.0, 2.3
    for z in (-hz, hz):
        for s in (-1, 1):
            beam(n, (s * 0.9, 0, z), (0, ridge + 0.15, z), F.BA, 0.08)
    beam(n, (0, ridge + 0.05, -hz - 0.25), (0, ridge + 0.05, hz + 0.25), F.BA, 0.08)
    for s in (-1, 1):
        pts = [(0, ridge + 0.12, -hz - 0.2), (0, ridge + 0.12, hz + 0.2), (s * hx, eave, hz + 0.1), (s * hx, eave, -hz - 0.1)]
        poly(n, pts, CV, (s * 0.8, 1, 0))
        poly(n, [(p[0], p[1] - 0.03, p[2]) for p in pts], CV, (-s * 0.8, -1, 0))
        for z in (-hz, 0, hz):
            beam(n, (s * hx, eave, z), (s * (hx + 0.9), 0.02, z * 1.1), M["trim_brown"], 0.02)
            box(n, s * (hx + 0.9) - 0.03, s * (hx + 0.9) + 0.03, 0, 0.25, z * 1.1 - 0.03, z * 1.1 + 0.03, TM)
    for i in range(8):
        x, z = rng.uniform(-1.3, -0.3), -1.8 + i * 0.48
        s = Mesh()
        box(s, -0.3, 0.3, 0, 0.26, -0.2, 0.2, CV)
        poly(s, [(-0.26, 0.26, -0.15), (0.26, 0.26, -0.15), (0.2, 0.32, 0), (-0.2, 0.32, 0)], CV, (0, 1, -0.4))
        poly(s, [(-0.2, 0.32, 0), (0.2, 0.32, 0), (0.26, 0.26, 0.15), (-0.26, 0.26, 0.15)], CV, (0, 1, 0.4))
        put(n, s, rot(ry=rng.uniform(-15, 15)), (x, 0.26 * (i % 3 == 1), z))
    for i in range(6):
        ammo_box(n, (0.75, 0.37 * (i % 2), -1.6 + (i // 2) * 1.1), 90 + rng.uniform(-4, 4), CO if i % 3 else LU, w=0.6, d=0.5, h=0.37)
    f = md.far
    p = Mesh()
    K.prism(p, [(-hx, eave), (hx, eave), (0, ridge)], -hz, hz, CV, CV, bottom=True)
    put(f, p)
    for s in (-1, 1):
        box(f, s * hx - 0.05, s * hx + 0.05, 0, eave, -hz, hz, CV)
    md.cols += [K.col_prism([(-hx, 0), (hx, 0), (hx, eave), (0, ridge), (-hx, eave)], -hz, hz)]
    W = md.wreck
    A.scorch(W, (-hx, hx, -hz, hz), s=1.3)
    for z in (-hz, hz):
        beam(W, (-0.9, 0, z), (rng.uniform(-0.3, 0.3), rng.uniform(0.6, 1.5), z), CH, 0.08)
    beam(W, (-0.2, 0.3, -hz - 0.25), (0.3, 1.2, hz + 0.25), CH, 0.08)
    K.slab(W, CV, 2.0, 2.6, rot(6, 15, 12), (1.0, 0.25, 0.4), t=0.03)
    F.burnt_bits(md, (-hx, hx, -hz, hz), rng, [CV, CO, CH], h=0.5, heaps=2, debris=4)
    return md


def dump_drums():
    """Eleven 55 gallon drums in three paints standing in two rows and three lying on a timber rack,
    a hand pump in one, the tent_bell's place (5.2 m square at most). It burns with a blast."""
    rng = seeded("dump_drums")
    md = Model()
    n = md.near
    paints = [M["drum_red"], M["drum_olive"], M["drum_grey"]]
    for j, z in enumerate((-1.3, -0.68)):
        for i in range(5 + j):
            F.drum(n, -1.6 + i * 0.62 + 0.31 * j + rng.uniform(-0.04, 0.04), z + rng.uniform(-0.03, 0.03), paints[int(rng.integers(3))], n=12)
    for z in (0.45, 1.3):
        box(n, -1.4, 1.2, 0, 0.22, z - 0.1, z + 0.1, TM)
    for i in range(3):
        d = Mesh()
        F.drum(d, 0, 0, paints[i % 3], n=12)
        put(n, d, rot(rx=90), (-1.0 + i * 0.68, 0.52, 1.32))
    beam(n, (-0.36, 0.88, -1.3), (-0.36, 1.6, -1.3), ST, 0.05)
    beam(n, (-0.36, 1.6, -1.3), (-0.36, 1.75, -0.82), ST, 0.035)
    f = md.far
    box(f, -1.95, 1.75, 0, 0.88, -1.62, -0.36, M["drum_red"])
    box(f, -1.4, 1.2, 0, 0.82, 0.95, 1.65, M["drum_olive"])
    md.cols += [col_box(-1.95, 1.75, 0, 0.9, -1.62, -0.36), col_box(-1.4, 1.2, 0, 0.85, 0.35, 1.7)]
    W = md.wreck
    A.scorch(W, (-2.0, 1.8, -1.7, 1.7), s=1.6)
    for j, z in enumerate((-1.3, -0.68)):
        for i in range(5 + j):
            if rng.uniform() < 0.5:
                F.drum(W, -1.6 + i * 0.62 + 0.31 * j, z, CH, tops=[rng.uniform(0.2, 0.75) for _ in range(8)])
    for i in range(5):
        d = Mesh()
        F.drum(d, 0, 0, CH if i % 2 else paints[i % 3], tops=[rng.uniform(0.4, 0.88) for _ in range(8)])
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(2.5, 5.0)
        put(W, A.lay(d, rot(rx=90, ry=math.degrees(a)), (r * math.cos(a), 0, r * math.sin(a)), sink=0.05))
    A.heap(W, CH, 0.0, 0.9, 1.0, 0.45, rng)
    md.debris += K.scatter(rng, (-1.8, 1.6, -1.5, 1.5), [TM, CH, M["drum_red"]], 4, big=0.5)
    A.far_plate(md, (-1.8, 1.6, -1.5, 1.5), 0.45)
    md.wreck_cols.append(col_box(-1.8, 1.6, 0, 0.7, -1.5, 1.5))
    return md


# ---- the table: (file, builder, label, standing atlas size, wreck atlas size)

MODELS = [
    # The file is flak_pit: flak_battery is the Plains battery's (plains.py). The committed file draws the ap_flak_battery textures; a rebake writes ap_flak_pit ones.
    ("flak_pit", flak_battery, "Flak battery: sandbagged pit, AA gun, ammunition", 1024, 512),
    ("dump_stack", dump_stack, "Supply dump: stacked boxes on pallets", 512, 256),
    ("dump_tarp", dump_tarp, "Supply dump: tarpaulin shelter", 512, 256),
    ("dump_drums", dump_drums, "Supply dump: fuel drums", 512, 256),
]


def photos(folder):
    """Each material's colour (linear) and normal, as farms.photos over this table."""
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
            out.append(B.Photo(stem, F.rings(), None, tile))
        elif asset == "GEN:stack":
            out.append(B.Photo(stem, F.stack(), None, tile))
        else:
            base = os.path.join(folder, asset)
            colour = B.repaint(B.load_photo(os.path.join(base, "diff_1k.jpg")), tint, paint, cover)
            normal = B.load_photo(os.path.join(base, "nor_gl_1k.jpg"))
            out.append(B.Photo(stem, colour, normal, tile))
        by[stem] = out[-1]
    return out


def main():
    import model_bake as B
    K.configure([t for _, _, t, *_ in MATS], CH)
    args = F.parse_args()
    folder = args.photos or os.path.join(args.data_root, ".scratchKeep", "appalachia-brief", "e11", "polyhaven")
    if not os.path.isdir(folder):
        raise SystemExit("no Poly Haven downloads at %s (MATERIALS.md says how to fetch them)" % folder)
    vb.reset_scene()
    os.makedirs(args.out, exist_ok=True)
    mats = [B.material(p) for p in photos(folder)]
    col_mat = bpy.data.materials.new("collision")
    B.setup(ao_distance=3.5)
    for name, build, label, near_size, wreck_size in MODELS:
        if args.only and name not in args.only:
            continue
        md = build()
        objs = K.objects(md, mats, col_mat, wreck=True)
        moving = [cb.to_object(part + "0", getattr(md, part), 0, mats) for part in ("turret", "gun") if hasattr(md, part)]
        objs += moving
        role = {o: o.name.split(".")[0] for o in objs}
        for o in objs:
            if "collision" not in role[o]:
                B.flip_uv0(o)
        pick = {r: [o for o in objs if role[o] == r or (r == "debris" and role[o].startswith("debris"))]
                for r in ("near0", "far", "wreck_near0", "wreck_far", "debris")}
        everything = list(bpy.context.scene.objects)
        B.bake("ap_" + name, [pick["near0"] + moving, pick["far"]], near_size, args.out, everything, A.look, shrink=pick["far"])
        B.bake("ap_" + name + "_wreck", [pick["wreck_near0"] + pick["debris"], pick["wreck_far"]], wreck_size,
               args.out, everything, A.look, normal=False, shrink=pick["wreck_far"])
        if name == "flak_pit":
            # The gunner's three points: empties, (x, -z, y) in Blender's frame.
            for mark_name, (x, y, z) in BATTERY_RIG.items():
                mark = bpy.data.objects.new(mark_name, None)
                mark.location = (x, -z, y)
                bpy.context.scene.collection.objects.link(mark)
                objs.append(mark)
                role[mark] = mark_name
        for o in objs:
            o.name = role[o]
        path = cb.export(objs, args.out, "", name, image_format="NONE")
        print("APPALACHIA %s: near0 %d%s, far %d, collision %d hull(s); wreck_near0 %d, wreck_far %d, debris %d piece(s) %d, "
              "wreck_collision %d; %s (%d bytes)" % (
                  name, md.near.triangles(),
                  "" if not moving else ", turret0 %d, gun0 %d" % (md.turret.triangles(), md.gun.triangles()),
                  md.far.triangles(), len(md.cols), md.wreck.triangles(), md.wreck_far.triangles(), len(md.debris),
                  sum(d.triangles() for d in md.debris), len(md.wreck_cols), path, os.path.getsize(path)))
        for o in objs:
            o.name = name + "|" + role[o]


if __name__ == "__main__":
    main()
