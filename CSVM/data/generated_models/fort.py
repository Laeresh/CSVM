"""The generated fort's models, a 1930s militia compound: a limewashed masonry wall in 16 m bays, its gate, a corner
tower with a twin machine gun, a barracks and an earth-covered magazine, each a destructible with a wreck and a far
stand-in.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species fort, its lines starting SORTIE:
the bake, the export and the render cells are sortie.py's, on this module's tables. The node contract is there too, and
the tower's gun is its machine-gun nest's.

Frames, metres, Y up. A wall bay and the gate run along X with the outside toward +Z, their walls sunk FOOT into the
ground so a bay on a slight slope shows no gap. The tower stands on its middle, its door toward -Z. The barracks' porch
and the magazine's doors face +Z.
"""

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import setpieces as S  # noqa: E402
import coal_town as A  # noqa: E402
import sortie as G  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import (V, Mesh, Model, beam, box, col_box, cylinder, door, face_on, moved, obox, poly, put,  # noqa: E402
                       rot, scatter, slab, window)

UP = K.UP
G.MATS += [
    # Limewash over rubble masonry, worn thin; the same wall where the wash has gone; the coping's bare stone.
    ("fort_wash", "rustic_stone_wall", 1.52, (1.0, 1.0, 1.0), (0.76, 0.72, 0.63), 0.86),
    ("fort_wash_low", "rustic_stone_wall", 1.52, (0.95, 0.90, 0.82), (0.60, 0.54, 0.44), 0.45),
    ("cap_stone", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.58, 0.55, 0.48), 0.8),
    ("deck_concrete", "dirty_concrete", 3.0, (0.72, 0.70, 0.65), None, 0.0),
    # A roof's iron at a texel of 4 cm, as the harbour's sheds have it.
    ("roof_olive", "rusty_corrugated_iron", 6.0, (1.0, 1.0, 1.0), (0.30, 0.31, 0.24), 0.72),
    ("sod_dry", "withered_grass", 2.0, (0.60, 0.60, 0.45), None, 0.0),
    ("rubble", "gravel_stones", 2.0, (0.92, 0.86, 0.74), None, 0.0),
]
G.M.clear()
G.M.update({name: i for i, (name, *_) in enumerate(G.MATS)})
M = G.M
CH, GL, ST, TM, CO = M["char"], M["glass"], M["steel"], M["timber"], M["concrete"]
LW, LL, CS, DK, RF, RB = M["fort_wash"], M["fort_wash_low"], M["cap_stone"], M["deck_concrete"], M["roof_olive"], M["rubble"]
K.configure([t for _, _, t, *_ in G.MATS], CH)

# ---- the kit's numbers (GeneratedKits.cs holds the bay)

BAY, FOOT = 16.0, 1.5
# The wall's height over the ground, its half thickness at the top and how far its outer face leans in over that height.
WALL_H, WALL_T, BATTER = 4.4, 0.45, 0.35
# The firing step behind the wall: its height and its width.
STEP_H, STEP_W = 2.9, 1.5
# The tower's half width at its foot and at its deck, the deck's height and the parapet over it.
TOWER_FOOT, TOWER_TOP, TOWER_H, PARAPET = 4.6, 4.0, 8.4, 0.95
TOWER_RIG = {k: (x, y + TOWER_H, z) for k, (x, y, z) in G.NEST_RIG.items()}


def worn(m, rng, p, q, out, h, count, k=LL, lean=0.0):
    """Patches along a wall face from p to q where the wash has come off, ragged polygons a few metres across. The face
    leans in lean metres a metre of height."""
    p, q, out = V(p), V(q), V(out)
    length = float(np.linalg.norm(q - p))
    d = (q - p) / length
    for _ in range(count):
        r = rng.uniform(0.35, 1.0)
        u, v = rng.uniform(r * 1.6, length - r * 1.6), rng.uniform(0.0, max(h - r, 0.1))
        pts = []
        for i in range(9):
            a = 2 * math.pi * i / 9
            s = r * rng.uniform(0.7, 1.15)
            y = min(max(v + s * math.sin(a), 0.02), h)
            pts.append(p + d * (u + 1.5 * s * math.cos(a)) + UP * y + out * (0.02 - lean * y))
        poly(m, pts, k, out + UP * lean)


def wire(m, x0, x1, y, z):
    """Barbed wire over a coping: iron pickets leaning out and three strands."""
    n = max(1, int(round((x1 - x0) / 4.0)))
    for i in range(n + 1):
        x = x0 + (x1 - x0) * i / n
        beam(m, (x, y, z), (x, y + 0.75, z + 0.35), ST, 0.05)
    for f in (0.35, 0.68, 0.98):
        beam(m, (x0, y + 0.75 * f, z + 0.35 * f), (x1, y + 0.75 * f, z + 0.35 * f), ST, 0.018)


def wall_shell(m, x0, x1, detail=True):
    """The wall's masonry from x0 to x1: a leaning outer face over a darker foot, the inner face and the coping."""
    zo, zf = WALL_T, WALL_T + BATTER
    lean = BATTER / WALL_H
    z = lambda y: zf - lean * max(y, 0.0)
    for ya, yb, k in ((-FOOT, 0.7, LL), (0.7, WALL_H, LW)):
        poly(m, [(x0, ya, z(ya)), (x1, ya, z(ya)), (x1, yb, z(yb)), (x0, yb, z(yb))], k, (0, 0.1, 1))
        poly(m, [(x0, ya, -WALL_T), (x1, ya, -WALL_T), (x1, yb, -WALL_T), (x0, yb, -WALL_T)], k, (0, 0, -1))
    if detail:
        box(m, x0, x1, WALL_H, WALL_H + 0.22, -WALL_T - 0.12, zo + 0.12, CS, bottom=True)
    else:
        poly(m, [(x0, WALL_H, -WALL_T), (x1, WALL_H, -WALL_T), (x1, WALL_H, zo), (x0, WALL_H, zo)], CS, UP)


def loophole(m, x, y=3.75):
    """A rifle slot through the wall over the firing step, in a dressed frame on the outside."""
    zf = WALL_T + BATTER - BATTER / WALL_H * y
    obox(m, (x, y, zf - 0.03), (0, 0, 1), -0.42, 0.42, -0.26, 0.26, 0.0, 0.08, CS)
    face_on(m, (x, y, zf + 0.05), (0, 0, 1), -0.24, 0.24, -0.09, 0.09, M["shade"], lift=0.01)
    face_on(m, (x, y, -WALL_T), (0, 0, -1), -0.3, 0.3, -0.14, 0.14, M["shade"], lift=0.01)


def firing_step(m, x0, x1, ladder=None):
    """The timber walk behind the wall on posts every 4 m, an open rail on its inner edge."""
    z0, z1 = -WALL_T - STEP_W, -WALL_T
    for i in range(3):
        a = z0 + (STEP_W / 3) * i
        box(m, x0, x1, STEP_H - 0.08, STEP_H, a + 0.02, a + STEP_W / 3 - 0.02, TM, bottom=True)
    n = int(round((x1 - x0) / 4.0))
    for i in range(n):
        x = x0 + 2.0 + 4.0 * i
        beam(m, (x, -0.3, z0 + 0.12), (x, STEP_H + 0.95, z0 + 0.12), TM, 0.14)
        beam(m, (x, STEP_H - 0.16, z0), (x, STEP_H - 0.16, z1), TM, 0.14)
        beam(m, (x, STEP_H - 1.0, z0 + 0.12), (x, STEP_H - 0.2, z0 + 0.95), TM, 0.1)
    for y in (STEP_H + 0.5, STEP_H + 0.92):
        beam(m, (x0, y, z0 + 0.12), (x1, y, z0 + 0.12), TM, 0.07)
    if ladder is not None:
        for s in (-0.25, 0.25):
            beam(m, (ladder + s, 0.0, z0 - 0.9), (ladder + s, STEP_H + 0.3, z0 - 0.02), TM, 0.08)
        for i in range(1, 8):
            f = i / 8.0
            y, zz = f * (STEP_H + 0.3), z0 - 0.9 + 0.88 * f
            beam(m, (ladder - 0.25, y, zz), (ladder + 0.25, y, zz), TM, 0.05)


def fort_wall():
    """A bay of the fort's wall, 16 m: battered limewashed rubble 4.4 m high with a buttress in its middle and half a one at
    each end, a stone coping under barbed wire, rifle slots, and a timber firing step behind it."""
    rng = G.seeded("fort_wall")
    md = Model()
    n, f = md.near, md.far
    h = BAY / 2
    zf = WALL_T + BATTER
    wall_shell(n, -h, h)
    wall_shell(f, -h, h, detail=False)
    worn(n, rng, (-h, 0.0, zf), (h, 0.0, zf), (0, 0, 1), 2.1, 5, lean=BATTER / WALL_H)
    worn(n, rng, (h, 0.0, -WALL_T), (-h, 0.0, -WALL_T), (0, 0, -1), 2.0, 4)
    for a, b in ((-h, -h + 0.45), (-0.45, 0.45), (h - 0.45, h)):
        # A buttress, its weathered top sloping back into the wall.
        prof = [(-FOOT, zf), (-FOOT, zf + 0.75), (2.3, zf + 0.45), (3.2, WALL_T + 0.1), (3.2, WALL_T)]
        for m in (n, f):
            for s, x in ((-1, a), (1, b)):
                if abs(x) < h - 0.01:
                    poly(m, [(x, y, z) for y, z in prof], LW, (s, 0, 0))
            for (ya, za), (yb, zb) in zip(prof[1:], prof[2:4]):
                poly(m, [(a, ya, za), (b, ya, za), (b, yb, zb), (a, yb, zb)], LW if yb < 2.5 else CS, (0, 0.3, 1))
    for x in (-6.0, -2.4, 2.4, 6.0):
        loophole(n, x)
    wire(n, -h, h, WALL_H + 0.2, 0.1)
    firing_step(n, -h, h, ladder=rng.uniform(-5.0, 5.0))
    box(f, -h, h, STEP_H - 0.1, STEP_H, -WALL_T - STEP_W, -WALL_T, TM, bottom=True)
    md.cols += [col_box(-h, h, -FOOT, WALL_H + 0.2, -WALL_T, zf)]
    # The wreck: the masonry down to broken courses, spilt outward, the firing step fallen in.
    W, F = md.wreck, md.wreck_far
    A.scorch(W, (-h, h, -2.4, 2.6), s=1.05)
    A.broken_wall(W, (-h, 0, zf - 0.1), (h, 0, zf - 0.1), (0, 0, 1), WALL_H, rng, LW, t=2 * WALL_T, lo=0.1, hi=0.55)
    for _ in range(6):
        A.heap(W, RB, rng.uniform(-h + 1.5, h - 1.5), rng.uniform(0.6, 2.4), rng.uniform(1.2, 2.3), rng.uniform(0.35, 0.8), rng, n=10)
    for _ in range(7):
        put(W, A.lay(K.plank(CH if rng.uniform() < 0.5 else TM, rng.uniform(2.0, 3.8), 0.4, 0.08, None, (0, 0, 0)),
                       rot(rng.uniform(-12, 12), rng.uniform(-60, 60), rng.uniform(-14, 14)), (rng.uniform(-h + 2, h - 2), 0, rng.uniform(-2.6, -1.0))))
    md.debris += scatter(rng, (-6, 6, -2, 2), [LL, TM, CH], 5)
    A.scorch(F, (-h, h, -2.4, 2.6), s=1.05, n=8)
    box(F, -h, h, 0.0, 1.3, -WALL_T, zf, LW)
    md.wreck_cols.append(col_box(-h, h, 0.0, 1.4, -WALL_T, zf))
    return md


def gatehouse(m, x, rng, far=False):
    """One of the gate's two guard rooms: a flat-roofed block 5 by 5 m with a slot each way and a sandbagged roof."""
    x0, x1, z0, z1, h = x - 2.4, x + 2.4, -3.0, 2.0, 5.6
    box(m, x0, x1, -FOOT, 0.7, z0, z1, LL, top=False)
    box(m, x0, x1, 0.7, h, z0, z1, LW, top=False)
    box(m, x0 - 0.15, x1 + 0.15, h, h + 0.25, z0 - 0.15, z1 + 0.15, CS, bottom=True)
    if far:
        box(m, x0 + 0.1, x1 - 0.1, h + 0.25, h + 0.95, z0 + 0.1, z1 - 0.1, M["burlap"])
        return
    side = 1 if x > 0 else -1
    for c, out in (((x, 1.7, z1), (0, 0, 1)), ((x - side * 2.4, 1.7, -0.5), (-side, 0, 0))):
        obox(m, c, out, -0.75, 0.75, -0.32, 0.32, 0.0, 0.1, CS)
        face_on(m, V(c) + V(out) * 0.1, out, -0.55, 0.55, -0.16, 0.16, M["shade"])
    door(m, (x, 0.0, z0), (0, 0, -1), 1.1, 2.2, M["door_green"], TM)
    worn(m, rng, (x0, 0.7, z1), (x1, 0.7, z1), (0, 0, 1), 1.6, 2)
    # The roof's parapet of bags, two courses, laid along the four edges.
    for layer in range(3):
        for p, q, out in K.sides((x0 + 0.3, x1 - 0.3, z0 + 0.3, z1 - 0.3)):
            p, q = V(p), V(q)
            length = float(np.linalg.norm(q - p))
            count = int(length / G.BAG_L)
            for i in range(count):
                c = p + (q - p) * (i + 0.5 * (layer % 2) + 0.25) / count + UP * (h + 0.25 + layer * G.COURSE)
                G.bag(m, c, math.atan2(out[2], out[0]), rng)


def gate_leaf(width, h=4.0):
    """A plank gate leaf hung at x = 0, reaching to x = width: battens, two ledges and a brace."""
    m = Mesh()
    box(m, 0.05, width - 0.03, 0.15, h, -0.05, 0.05, M["door_green"], bottom=True)
    for y in (0.6, h - 0.6):
        box(m, 0.05, width - 0.03, y - 0.12, y + 0.12, 0.05, 0.12, TM, bottom=True)
        box(m, 0.05, width - 0.03, y - 0.12, y + 0.12, -0.12, -0.05, TM, bottom=True)
    beam(m, (0.2, 0.7, 0.1), (width - 0.2, h - 0.7, 0.1), TM, 0.14)
    return m


def fort_gate():
    """The gate's bay, 16 m: two guard rooms with sandbagged roofs, a beam across between them and two plank leaves, one of
    them standing open into the fort."""
    rng = G.seeded("fort_gate")
    md = Model()
    n, f = md.near, md.far
    h, half = BAY / 2, 3.1
    for m in (n, f):
        for s in (-1, 1):
            gatehouse(m, s * 5.5, rng, far=m is f)
            wall_shell(m, *sorted((s * 7.8, s * h)), detail=m is n)
        box(m, -half - 0.4, half + 0.4, 4.55, 5.05, -0.35, 0.35, TM, bottom=True)
    leaf = gate_leaf(half)
    put(n, leaf, None, (-half, 0.0, 0.0))
    put(n, leaf, rot(ry=-180 - 78), (half, 0.0, 0.0))
    put(f, leaf, None, (-half, 0.0, 0.0))
    for x in (-half + 0.1, half - 0.1):
        beam(n, (x, 0.0, -0.2), (x, 4.6, -0.2), TM, 0.24)
    # A hanging lamp on the beam, and a sentry's bench.
    beam(n, (0.0, 4.6, 0.3), (0.0, 4.3, 0.3), ST, 0.04)
    A.frustum(n, 0.0, 0.3, 0.08, 0.3, 4.05, 4.3, 8, ST, top=ST)
    for s in (-1, 1):
        md.cols.append(col_box(*sorted((s * 3.1, s * h)), -FOOT, 5.9, -3.0, 2.0))
    md.cols += [col_box(-half - 0.4, half + 0.4, 4.55, 5.05, -0.35, 0.35), col_box(-half, 0.0, 0.0, 4.0, -0.12, 0.12)]
    W, F = md.wreck, md.wreck_far
    A.scorch(W, (-h, h, -4.2, 3.4), s=1.05)
    A.scorch(F, (-h, h, -4.2, 3.4), s=1.05, n=8)
    for s in (-1, 1):
        rect = (s * 5.5 - 2.4, s * 5.5 + 2.4, -3.0, 2.0)
        for p, q, out in K.sides(rect):
            A.broken_wall(W, p, q, out, 5.4, rng, LW, t=0.4, lo=0.15, hi=0.6)
        A.heap(W, RB, s * 5.5, -0.5, 1.9, 1.3, rng, n=10)
        slab(W, CS, 3.6, 3.2, rot(rng.uniform(8, 18), rng.uniform(0, 40), rng.uniform(-22, 22)), (s * 5.3, 1.5, -0.2), t=0.25)
        box(F, rect[0], rect[1], 0.0, 2.2, rect[2], rect[3], LW)
        md.wreck_cols.append(col_box(rect[0], rect[1], 0.0, 2.2, rect[2], rect[3]))
    put(W, A.lay(A.charred(leaf, rng, 0.5), rot(rx=86, ry=14), (-2.6, 0, 2.2)))
    beam(W, (-3.4, 0.3, 0.4), (2.6, 1.7, -0.6), CH, 0.45)
    md.debris += scatter(rng, (-6, 6, -3, 3), [LL, TM, CH], 7)
    return md


def tower_shaft(m, rng=None):
    """The tower's battered masonry to its deck, and the parapet round it."""
    a, b, h = TOWER_FOOT, TOWER_TOP, TOWER_H
    lean = (a - b) / h
    half = lambda y: a - lean * max(y, 0.0)
    for y0, y1, k in ((-FOOT, 0.9, LL), (0.9, h, LW)):
        S.frustum_rect(m, half(y0), half(y0), half(y1), half(y1), y0, y1, k)
    # A string course under the deck, then the parapet: outer face, inner face and coping.
    box(m, -b - 0.18, b + 0.18, h - 0.3, h, -b - 0.18, b + 0.18, CS, bottom=True)
    top = h + PARAPET
    box(m, -b, b, h, top, -b, b, LW, top=False)
    inner = b - 0.45
    for p, q, out in K.sides((-inner, inner, -inner, inner)):
        p, q = V(p), V(q)
        poly(m, [p + UP * h, q + UP * h, q + UP * top, p + UP * top], LW, -V(out))
    ring = [(-b - 0.06, b + 0.06, -b - 0.06, -inner + 0.04), (-b - 0.06, b + 0.06, inner - 0.04, b + 0.06),
            (-b - 0.06, -inner + 0.04, -inner, inner), (inner - 0.04, b + 0.06, -inner, inner)]
    for x0, x1, z0, z1 in ring:
        box(m, x0, x1, top, top + 0.14, z0, z1, CS)
    poly(m, [(-inner, h + 0.01, -inner), (inner, h + 0.01, -inner), (inner, h + 0.01, inner), (-inner, h + 0.01, inner)], DK, UP)


def fort_tower():
    """A corner tower: battered masonry 9 m square at its foot, a deck 8.4 m up behind a parapet, a twin machine gun on a
    pintle in a ring of bags there, rifle slots below, and a stair door on the inside."""
    rng = G.seeded("fort_tower")
    md = Model()
    n, f = md.near, md.far
    b, h = TOWER_TOP, TOWER_H
    lean = (TOWER_FOOT - TOWER_TOP) / TOWER_H
    tower_shaft(n)
    tower_shaft(f)
    for p, q, out in K.sides((-1, 1, -1, 1)):
        o = V(out)
        side = np.cross(UP, o)
        at = lambda y, off: o * (TOWER_FOOT - lean * y) + UP * y + side * off
        for y, off in ((3.4, -1.9), (3.4, 1.9), (6.3, 0.0)):
            if out[2] < 0 and y < 5:
                continue
            obox(n, at(y, off) - o * 0.04, out, -0.32, 0.32, -0.6, 0.6, 0.0, 0.12, CS)
            face_on(n, at(y, off) + o * 0.08, out, -0.12, 0.12, -0.42, 0.42, M["shade"])
        lo, hi = at(0.9, -4.2), at(0.9, 4.2)
        worn(n, rng, lo, hi, out, 3.0, 4, lean=lean)
        # The corners' quoins, long and short.
        for i in range(8):
            y = 0.2 + i
            w = 1.0 if i % 2 else 0.6
            r = TOWER_FOOT - lean * y
            obox(n, o * (r - 0.05) + UP * y + side * r, out, -w, 0.03, 0.0, 0.86, 0.0, 0.1, CS)
            obox(n, o * (r - 0.05) + UP * y - side * r, out, -0.03, 1.6 - w, 0.0, 0.86, 0.0, 0.1, CS)
    foot = -TOWER_FOOT
    door(n, (0.0, 0.0, foot), (0, 0, -1), 1.2, 2.3, M["door_green"], TM)
    obox(n, (0.0, 2.45, foot + 0.1), (0, 0, -1), -1.0, 1.0, 0.0, 0.3, 0.0, 0.3, CS)
    # The deck: the hatch over the stair, the gun's ring of bags with its gap toward it, and ammunition along the wall.
    box(n, 1.7, 3.1, h, h + 0.75, -3.3, -1.9, TM)
    slab(n, RF, 1.7, 1.7, rot(rz=-12), (2.4, h + 0.95, -2.6), t=0.06)
    deck = Mesh()
    G.ring(deck, rng, courses=4, inner=G.NEST_IN, gap=22.0)
    G.nest_post(deck)
    put(n, deck, rot(ry=180), (0.0, h, 0.0))
    for x, z, ry in ((-3.0, -2.6, 4), (-3.0, -2.0, -5), (-2.9, 2.9, 88), (2.9, 2.6, 12)):
        G.ammo_box(n, (x, h + 0.01, z), ry)
    G.ammo_box(n, (-3.0, h + 0.35, -2.3), 0)
    A.frustum(f, 0, 0, G.NEST_IN + G.BAG_W, G.NEST_IN + 0.9 * G.BAG_W, h, h + 0.7, 8, M["burlap"], top=M["earth"])
    py = TOWER_RIG["gun"][1]
    box(f, -0.5, 0.5, py - 0.4, py + 0.3, -0.6, -0.5, M["armour"])
    box(f, -0.2, 0.2, py, py + 0.12, -1.45, 0.3, M["gun_olive"])
    md.turret = moved(G.nest_yoke(), None, (0, h, 0))
    md.gun = moved(G.nest_guns(), None, (0, h, 0))
    lo, hi = Mesh(), Mesh()
    S.frustum_rect(lo, TOWER_FOOT, TOWER_FOOT, b, b, -FOOT, h, 0, top=0)
    poly(lo, [(-TOWER_FOOT, -FOOT, -TOWER_FOOT), (TOWER_FOOT, -FOOT, -TOWER_FOOT), (TOWER_FOOT, -FOOT, TOWER_FOOT), (-TOWER_FOOT, -FOOT, TOWER_FOOT)], 0, -UP)
    md.cols.append(lo)
    for x0, x1, z0, z1 in ((-b, b, -b, -b + 0.45), (-b, b, b - 0.45, b), (-b, -b + 0.45, -b, b), (b - 0.45, b, -b, b)):
        md.cols.append(col_box(x0, x1, h, h + PARAPET, z0, z1))
    md.cols.append(col_box(-0.3, 0.3, h, h + 1.0, -0.3, 0.3))
    # The wreck: two corners still standing, the rest down in a mound, the gun thrown off it.
    W, F = md.wreck, md.wreck_far
    r = TOWER_FOOT
    A.scorch(W, (-r - 1.5, r + 1.5, -r - 1.5, r + 1.5), s=1.1)
    for p, q, out in K.sides((-r, r, -r, r)):
        A.broken_wall(W, p, q, out, 7.2, rng, LW, t=0.8, lo=0.12, hi=0.5)
    for _ in range(9):
        A.heap(W, RB if rng.uniform() < 0.8 else CH, rng.uniform(-r, r), rng.uniform(-r, r), rng.uniform(1.8, 3.2), rng.uniform(0.7, 1.7), rng, n=11)
    for i in range(3):
        slab(W, DK, 3.4, 2.8, rot(rng.uniform(-26, 26), rng.uniform(0, 90), rng.uniform(-26, 26)), (rng.uniform(-2, 2), 2.2 + 0.5 * i, rng.uniform(-2, 2)), t=0.35)
    for i in range(18):
        a, d = rng.uniform(0, 2 * math.pi), rng.uniform(r, r + 3.0)
        G.bag(W, (d * math.cos(a), 0.0, d * math.sin(a)), rng.uniform(0, 2 * math.pi), rng, sink=0.03)
    put(W, A.lay(A.charred(G.nest_guns(), rng, 0.45), rot(ry=115, rz=6), (-r - 1.4, 0, 1.3), sink=0.04))
    md.debris += scatter(rng, (-4, 4, -4, 4), [LL, CS, TM, CH], 8, big=1.2)
    A.scorch(F, (-r - 1.5, r + 1.5, -r - 1.5, r + 1.5), s=1.1, n=8)
    S.frustum_rect(F, r, r, 2.4, 2.4, 0.0, 2.8, RB, top=CH)
    md.wreck_cols.append(col_box(-r, r, 0.0, 2.6, -r, r))
    return md


BARRACKS = (-16.0, 16.0, -4.5, 4.5)
BARRACKS_E, BARRACKS_R = 3.7, 6.2


def barracks_shell(m):
    x0, x1, z0, z1 = BARRACKS
    box(m, x0, x1, -0.6, 0.5, z0 - 0.08, z1 + 0.08, LL, top=False)
    box(m, x0, x1, 0.5, BARRACKS_E, z0, z1, LW, top=False)
    A.ridge_roof(m, x0, x1, z1, BARRACKS_E, BARRACKS_R, RF, over=0.5, ends=LW)


def fort_barracks():
    """A barracks, 32 by 9 m: limewashed masonry under an iron roof, a porch on posts along its front, three doors and a
    window to each bunk bay, ridge ventilators and two stovepipes."""
    rng = G.seeded("fort_barracks")
    md = Model()
    n, f = md.near, md.far
    x0, x1, z0, z1 = BARRACKS
    E, R = BARRACKS_E, BARRACKS_R
    barracks_shell(n)
    barracks_shell(f)
    doors = (-10.5, 0.0, 10.5)
    for s, z in ((1, z1), (-1, z0)):
        for x in np.arange(x0 + 2.0, x1 - 1.0, 3.0):
            if s > 0 and min(abs(x - d) for d in doors) < 1.4:
                continue
            window(n, (x, 2.1, z), (0, 0, s), 1.0, 1.3, M["trim_white"], GL)
            face_on(f, (x, 2.1, z), (0, 0, s), -0.5, 0.5, -0.65, 0.65, GL, lift=0.03)
            for u in (-0.85, 0.85):
                obox(n, (x + u, 2.1, z), (0, 0, s), -0.27, 0.27, -0.68, 0.68, 0.0, 0.05, M["door_green"])
        worn(n, rng, (x0, 0.5, z), (x1, 0.5, z), (0, 0, s), 1.2, 7)
    for x in doors:
        door(n, (x, 0.35, z1), (0, 0, 1), 1.1, 2.2, M["door_green"], TM)
        face_on(f, (x, 0.35, z1), (0, 0, 1), -0.55, 0.55, 0.0, 2.2, M["door_green"], lift=0.03)
    for s, x in ((-1, x0), (1, x1)):
        window(n, (x, 2.1, -1.8), (s, 0, 0), 1.0, 1.3, M["trim_white"], GL)
        window(n, (x, 2.1, 1.8), (s, 0, 0), 1.0, 1.3, M["trim_white"], GL)
        obox(n, (x, E + 1.1, 0), (s, 0, 0), -0.5, 0.5, -0.4, 0.4, 0.0, 0.06, TM)
        for i in range(4):
            obox(n, (x, E + 0.8 + 0.18 * i, 0), (s, 0, 0), -0.44, 0.44, 0.0, 0.05, 0.04, 0.12, M["shade"])
    # The porch: a plank floor on a stone curb, posts every 4 m, and a lean-to roof off the eave.
    pz = z1 + 2.4
    for m in (n, f):
        box(m, x0, x1, -0.4, 0.32, z1, pz, LL, top=False)
        poly(m, [(x0, 0.32, z1), (x1, 0.32, z1), (x1, 0.32, pz), (x0, 0.32, pz)], TM, UP)
        roof = Mesh()
        box(roof, x0 - 0.3, x1 + 0.3, 0.0, 0.07, 0.0, 2.95, RF, bottom=True)
        put(m, roof, rot(rx=13), (0.0, E - 0.05, z1 + 0.1))
    for x in np.arange(x0 + 0.3, x1, (x1 - x0 - 0.6) / 8):
        beam(n, (x, 0.3, pz - 0.15), (x, 3.0, pz - 0.15), TM, 0.16)
        beam(n, (x, 2.5, pz - 0.15), (x + (0.5 if x < x1 - 1 else -0.5), 3.0, pz - 0.15), TM, 0.09)
    beam(n, (x0 + 0.2, 3.0, pz - 0.15), (x1 - 0.2, 3.0, pz - 0.15), TM, 0.16)
    for x in doors:
        K.stairs(n, (x, 0.0, pz), (0, 0, 1), 1.6, 0.32, 2, CS)
    for x in (-4.0, 6.0):
        box(n, x - 1.0, x + 1.0, 0.72, 0.8, z1 + 0.3, z1 + 0.7, TM, bottom=True)
        for u in (-0.8, 0.8):
            box(n, x + u - 0.06, x + u + 0.06, 0.32, 0.72, z1 + 0.35, z1 + 0.65, TM)
    # Rainwater butts at the corners, ventilators on the ridge, the stoves' pipes.
    for x in (x0 - 0.6, x1 + 0.6):
        cylinder(n, x, z0 + 0.6, 0.42, 0.0, 1.15, 10, TM, top=M["shade"])
    for x in (-8.0, 8.0):
        for m in (n, f):
            box(m, x - 0.7, x + 0.7, R - 0.35, R + 0.55, -0.6, 0.6, M["shade"], top=False)
            box(m, x - 0.95, x + 0.95, R + 0.55, R + 0.68, -0.95, 0.95, RF, bottom=True)
        for i in range(3):
            for s in (-1, 1):
                obox(n, (x, R - 0.05 + 0.19 * i, s * 0.6), (0, 0, s), -0.7, 0.7, 0.0, 0.05, 0.0, 0.09, TM)
    for x in (-4.0, 12.0):
        cylinder(n, x, -2.0, 0.13, R - 1.5, R + 1.1, 8, ST)
        cylinder(n, x, -2.0, 0.24, R + 1.2, R + 1.28, 8, ST, top=ST, cone=0.16, bottom=ST)
        box(f, x - 0.13, x + 0.13, R - 1.5, R + 1.3, -2.13, -1.87, ST)
    house = Mesh()
    K.prism(house, [(-z1, -0.6), (z1, -0.6), (z1, E), (0, R), (-z1, E)], x0, x1, 0, 0, bottom=True)
    md.cols += [moved(house, rot(ry=90)), col_box(x0, x1, -0.4, 3.3, z1, pz)]
    A.burnt_masonry(md, BARRACKS, E, LW, RF, rng, far_h=1.7)
    for x in (-11.0, -5.0, 9.0):
        slab(md.wreck, RF if x < 0 else CH, 6.0, 4.4, rot(rng.uniform(-10, 10), rng.uniform(-20, 20), rng.uniform(-12, 12)), (x, 1.2, rng.uniform(-1.5, 1.5)), t=0.07)
    for x in np.arange(x0 + 0.3, x1, 7.8):
        beam(md.wreck, (x, 0.0, pz - 0.15), (x + rng.uniform(-0.4, 0.4), rng.uniform(0.9, 2.8), pz - 0.15 + rng.uniform(-0.3, 0.3)), CH, 0.16)
    return md


def mound(m, rng, hx, hz0, hz1, h, k):
    """The magazine's earth: a rounded bank over the vault from z = hz0 back to a flat front at z = hz1."""
    xs = np.linspace(-1.0, 1.0, 13)
    zs = np.linspace(0.0, 1.0, 8)
    grid = []
    for j, v in enumerate(zs):
        row = []
        for u in xs:
            # The bank falls away to both sides and to the back, and is cut off square at the front.
            side = max(0.0, 1.0 - abs(u) ** 2.6)
            back = min(1.0, (v / 0.42)) ** 0.75 if v < 0.42 else 1.0
            y = h * side ** 0.7 * back
            jitter = 0.0 if y <= 0.01 or j == len(zs) - 1 else rng.uniform(-0.14, 0.14)
            row.append(V((u * hx, max(y + jitter, -0.3), hz0 + (hz1 - hz0) * v)))
        grid.append(row)
    for j in range(len(zs) - 1):
        for i in range(len(xs) - 1):
            a, b, c, d = grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]
            for tri in ((a, b, c), (a, c, d)):
                if max(p[1] for p in tri) > 0.01:
                    nrm = np.cross(tri[1] - tri[0], tri[2] - tri[0])
                    poly(m, list(tri), k, nrm if nrm[1] > 0 else -nrm)


def fort_magazine():
    """The powder magazine: a concrete vault under an earth bank 20 m wide, a formed front with wing walls and a steel double
    door, two ventilators through the turf, and a blast wall of bags before the door."""
    rng = G.seeded("fort_magazine")
    md = Model()
    n, f = md.near, md.far
    SD = M["sod_dry"]
    front, h = 7.0, 5.0
    mound(n, rng, 10.0, -9.0, front - 0.4, h, SD)
    mound(f, G.seeded("fort_magazine"), 10.0, -9.0, front - 0.4, h, SD)
    for m in (n, f):
        # The front: a stepped wall holding the bank, thicker round the door.
        for a, b, y in ((-3.6, 3.6, 5.5), (-6.4, -3.6, 4.6), (3.6, 6.4, 4.6), (-9.4, -6.4, 2.7), (6.4, 9.4, 2.7)):
            box(m, a, b, -FOOT, y, front - 0.6, front, CO, top=False)
            box(m, a - 0.08, b + 0.08, y, y + 0.18, front - 0.75, front + 0.12, CS, bottom=True)
        for s in (-1, 1):
            box(m, *sorted((s * 3.2, s * 3.9)), -FOOT, 3.6, front, front + 3.2, CO)
    box(n, -2.3, 2.3, 3.2, 3.6, front, front + 1.0, CS, bottom=True)
    face_on(n, (0, 0, front), (0, 0, 1), -1.9, 1.9, 0.0, 3.0, M["shade"], lift=0.02)
    face_on(f, (0, 0, front), (0, 0, 1), -1.7, 1.7, 0.0, 2.9, M["oxide"], lift=0.04)
    for s in (-1, 1):
        obox(n, (s * 0.86, 0.05, front), (0, 0, 1), -0.82, 0.82, 0.0, 2.85, 0.03, 0.14, M["oxide"])
        for y in (0.5, 1.4, 2.3):
            obox(n, (s * 0.86, y, front), (0, 0, 1), -0.82, 0.82, -0.05, 0.05, 0.14, 0.2, ST)
        obox(n, (s * 0.2, 1.4, front), (0, 0, 1), -0.05, 0.05, -0.25, 0.25, 0.2, 0.3, ST)
        # A ventilator cowl through the turf.
        for m in (n, f):
            cylinder(m, s * 3.6, -1.5, 0.28, 3.4, 5.5, 8, ST)
            cylinder(m, s * 3.6, -1.5, 0.5, 5.6, 5.7, 8, ST, top=ST, cone=0.25, bottom=ST)
    worn(n, rng, (-6.4, 0.2, front), (-3.7, 0.2, front), (0, 0, 1), 3.4, 2, k=M["cap_stone"])
    # The blast wall: bags two deep, and a stack of boxes on the apron.
    for depth in range(2):
        for layer in range(8):
            for i in range(9):
                x = -2.7 + 0.62 * (i + 0.5 * (layer % 2))
                G.bag(n, (x, layer * G.COURSE, front + 6.2 + 0.42 * depth), math.pi / 2, rng)
    box(f, -2.8, 2.9, 0.0, 1.4, front + 6.0, front + 6.85, M["burlap"])
    poly(n, [(-3.2, 0.04, front), (3.2, 0.04, front), (3.2, 0.04, front + 5.4), (-3.2, 0.04, front + 5.4)], DK, UP)
    for i, (x, z) in enumerate(((2.3, 1.2), (2.3, 1.75), (2.35, 2.4), (-2.4, 1.4))):
        G.ammo_box(n, (x, 0.05, front + z), 90 + 4 * i)
    G.ammo_box(n, (2.3, 0.39, front + 1.5), 86)
    prof = [(-10.0, -0.5), (10.0, -0.5), (8.4, 3.0), (5.0, h), (-5.0, h), (-8.4, 3.0)]
    md.cols += [K.col_prism(prof, -5.6, front), col_box(-7.5, 7.5, -0.5, 2.0, -8.4, -5.6), col_box(-2.8, 2.9, 0.0, 1.4, front + 6.0, front + 6.85)]
    for s in (-1, 1):
        md.cols.append(col_box(*sorted((s * 3.2, s * 3.9)), -FOOT, 3.6, front, front + 3.2))
    # The wreck: the bank blown open to a ring round a crater, the front fallen outward in slabs.
    W, F = md.wreck, md.wreck_far
    A.scorch(W, (-13, 13, -12, 14), s=1.15)
    A.scorch(F, (-13, 13, -12, 14), s=1.15, n=8)
    for m, k in ((W, 18), (F, 10)):
        ring_rng = G.seeded("fort_magazine_ring")
        tops = [ring_rng.uniform(1.0, 3.0) for _ in range(k)]
        pt = lambda i, r, y: V((r * 1.15 * math.cos(2 * math.pi * i / k), y, -1.0 + r * math.sin(2 * math.pi * i / k)))
        for i in range(k):
            a, b = tops[i], tops[(i + 1) % k]
            for r0, y0, y1, r1, kk in ((9.6, (0.0, 0.0), (a, b), 6.6, SD), (6.6, (a, b), (0.06, 0.06), 3.4, CH)):
                quad = [pt(i, r0, y0[0]), pt(i + 1, r0, y0[1]), pt(i + 1, r1, y1[1]), pt(i, r1, y1[0])]
                poly(m, quad[:3], kk, UP)
                poly(m, [quad[0], quad[2], quad[3]], kk, UP)
    for i in range(8):
        slab(W, CO if i % 3 else CH, rng.uniform(1.8, 3.6), rng.uniform(1.6, 3.0), rot(rng.uniform(-30, 30), rng.uniform(0, 90), rng.uniform(-30, 30)),
             (rng.uniform(-8, 8), rng.uniform(0.4, 1.3), front + rng.uniform(-1.0, 6.0)), t=0.5)
    for s in (-1, 1):
        A.broken_wall(W, *(((-9.4, 0, front), (-5.2, 0, front)) if s < 0 else ((5.2, 0, front), (9.4, 0, front))), (0, 0, 1), 3.6, rng, CO, t=0.6)
    md.debris += scatter(rng, (-9, 9, -6, 9), [CO, CO, M["oxide"], CH], 12, big=1.6)
    md.wreck_cols.append(col_box(-9.5, 9.5, 0.0, 1.6, -9.0, 8.0))
    return md


G.RIGS = {"fort_tower": TOWER_RIG}
G.MODELS = [
    ("fort_wall", fort_wall, "Fort wall, 16 m bay", 1024, 512),
    ("fort_gate", fort_gate, "Fort gate, 16 m bay", 1024, 512),
    ("fort_tower", fort_tower, "Fort corner tower, twin machine gun", 1024, 512),
    ("fort_barracks", fort_barracks, "Fort barracks, 32 by 9 m", 1024, 512),
    ("fort_magazine", fort_magazine, "Fort magazine under its bank", 1024, 512),
]
LIT = ("fort_barracks",)


def panes():
    """Writes the lit models' <model>.panes.json beside the models, with no bake."""
    for name, build, *_ in G.MODELS:
        if name in LIT:
            count = K.write_panes(os.path.join(HERE, "models", name + ".panes.json"), build().near, {GL: [(0, 0, 1, 1)]})
            print("SORTIE %s: %d window(s)" % (name, count))


if __name__ == "__main__":
    panes() if "--panes" in sys.argv else G.main()
