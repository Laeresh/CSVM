"""The generated worlds' two ruins of trade: the Plains' grain town, burnt out years ago (a gutted concrete elevator, a
timber one's charred crib, brick stores and a bank with no roofs, a church's ribs, a house's chimney, a rusted water tower
and the street between) and Appalachia's abandoned ironworks (a blast furnace with its hot stoves, an old stone stack, a
chimney, the foundry's shell, the blowing engine, coke ovens and a slag heap).

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species derelicts, its lines starting
SETPIECES: the bake, the export and the render cells are setpieces.py's and the walls ruins.py's, on this module's tables.
The street and the slag heap stand and never die. Every other model is a destructible with a wreck and a far stand-in.

Frames, metres, Y up, each model's front toward +Z and its origin on the ground under its middle. A bay runs along X, BAY long.
"""

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ruins as R  # noqa: E402
import setpieces as S  # noqa: E402
import coal_town as A  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import (V, Mesh, Model, beam, box, col_box, col_cyl, cylinder, face_on, obox, poly, put, rot)  # noqa: E402
from ruins import BAY, FOOT, UP, arch, blocks, growth, fringe, heaps, lintel, seeded, stones, wall_col, worn_top  # noqa: E402

S.MATS += [
    # The town: brick and stone as the fire left them, soot, charred timber new and silvered, ash and dry grass.
    ("old_brick", "red_brick", 1.4, (0.82, 0.72, 0.64), None, 0.0),
    ("dim_brick", "red_brick", 1.4, (0.56, 0.48, 0.43), None, 0.0),
    ("soot_brick", "red_brick", 1.4, (0.30, 0.27, 0.26), None, 0.0),
    ("bank_stone", "sandstone_blocks_05", 3.0, (1.0, 0.95, 0.86), None, 0.0),
    ("bank_soot", "sandstone_blocks_05", 3.0, (0.34, 0.32, 0.30), None, 0.0),
    ("old_char", "weathered_planks", 2.0, (1.0, 1.0, 1.0), (0.075, 0.072, 0.07), 0.8),
    ("grey_char", "weathered_planks", 2.0, (1.0, 1.0, 1.0), (0.24, 0.23, 0.22), 0.7),
    ("silo_old", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.50, 0.475, 0.42), 0.55),
    ("silo_dim", "dirty_concrete", 3.0, (0.8, 0.8, 0.8), (0.25, 0.24, 0.22), 0.55),
    ("silo_soot", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.13, 0.125, 0.12), 0.75),
    ("silo_band", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.40, 0.17, 0.12), 0.65),
    ("ash", "gravel_stones", 2.0, (1.0, 1.0, 1.0), (0.25, 0.24, 0.225), 0.65),
    ("brick_rubble", "gravel_stones", 3.0, (1.0, 1.0, 1.0), (0.34, 0.215, 0.16), 0.7),
    ("dust", "gravel_stones", 3.0, (1.0, 1.0, 1.0), (0.47, 0.41, 0.31), 0.8),
    ("dry_grass", "withered_grass", 2.0, (1.0, 1.0, 1.0), (0.42, 0.37, 0.19), 0.65),
    # The works: rust on plate, on girders and on roofing, the stacks' rubble stone and slag.
    ("rust_plate", "rusty_metal_sheet", 3.0, (1.0, 0.95, 0.9), (0.30, 0.165, 0.10), 0.6),
    ("rust_dark", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.21, 0.115, 0.07), 0.65),
    ("rust_pale", "rusty_metal_sheet", 3.0, (1.0, 1.0, 1.0), (0.40, 0.31, 0.24), 0.55),
    ("rust_tin", "rusty_corrugated_iron", 2.0, (0.9, 0.85, 0.8), (0.25, 0.14, 0.09), 0.62),
    ("stack_stone", "rustic_stone_wall", 2.6, (0.95, 0.92, 0.85), None, 0.0),
    ("stack_soot", "rustic_stone_wall", 2.6, (0.36, 0.33, 0.30), None, 0.0),
    ("works_sod", "withered_grass", 2.0, (1.0, 1.0, 1.0), (0.215, 0.265, 0.09), 0.8),
    ("slag", "gravel_stones", 4.0, (1.0, 1.0, 1.0), (0.17, 0.17, 0.18), 0.6),
]
S.M.clear()
S.M.update({name: i for i, (name, *_) in enumerate(S.MATS)})
M = S.M
OB, DB, SB, BS, BK = M["old_brick"], M["dim_brick"], M["soot_brick"], M["bank_stone"], M["bank_soot"]
OC, GC, CO, CD, CS, BD = M["old_char"], M["grey_char"], M["silo_old"], M["silo_dim"], M["silo_soot"], M["silo_band"]
AH, BR, DU, DG = M["ash"], M["brick_rubble"], M["dust"], M["dry_grass"]
RP, RD, RL, RT = M["rust_plate"], M["rust_dark"], M["rust_pale"], M["rust_tin"]
SS, SK, SL = M["stack_stone"], M["stack_soot"], M["slag"]
HO, SO, DR = M["hollow"], M["works_sod"], M["dressed_tan"]
K.configure([t for _, _, t, *_ in S.MATS], M["char"])
S.STAINED += ("old_brick", "silo_old", "stack_stone", "bank_stone")
BRICK, STACK = (OB, DB, DB), (SS, SK, SS)


# ---- walls, pipes and fallen timber

def wall(*args, step=99.0, **kw):
    """ruins.wall cut only where its top line and its openings need it."""
    R.wall(*args, step=step, **kw)


def shell(m, cx, cz, prof, n, skin, tops=None, gone=None, t=0.3, phase=0.0):
    """A round wall over the levels prof [(radius, height)], t thick. tops gives each corner's height where it broke off,
    gone(i, j) names cells missing. skin is (outside, inside, broken edge); its outside may be a function of (i, j)."""
    top = [prof[-1][1]] * n if tops is None else list(tops)
    rs, ys = [r for r, _ in prof], [y for _, y in prof]

    def at(i, j, inner):
        y = min(ys[j], top[i % n])
        r = float(np.interp(y, ys, rs)) - (t if inner else 0.0)
        a = math.radians(phase) + 2 * math.pi * i / n
        return V((cx + r * math.cos(a), y, cz + r * math.sin(a)))

    def there(i, j):
        return 0 <= j < len(prof) - 1 and max(top[i % n], top[(i + 1) % n]) > ys[j] + 0.02 and not (gone and gone(i % n, j))

    def face(pts, k, out):
        pts = [p for i, p in enumerate(pts) if np.linalg.norm(p - pts[i - 1]) > 1e-3]
        if len(pts) > 2:
            poly(m, pts, k, out)

    for i in range(n):
        a = math.radians(phase) + 2 * math.pi * (i + 0.5) / n
        way, along = V((math.cos(a), 0.0, math.sin(a))), V((-math.sin(a), 0.0, math.cos(a)))
        for j in range(len(prof) - 1):
            if not there(i, j):
                continue
            ring = ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))
            face([at(*c, False) for c in ring], skin[0](i, j) if callable(skin[0]) else skin[0], way)
            if skin[1] is None:
                continue
            face([at(*c, True) for c in ring], skin[1], -way)
            for near, (p, q), out in ((there(i, j + 1), (ring[3], ring[2]), UP), (j == 0 or there(i, j - 1), (ring[0], ring[1]), -UP),
                                      (there(i - 1, j), (ring[0], ring[3]), -along), (there(i + 1, j), (ring[1], ring[2]), along)):
                if not near:
                    face([at(*p, False), at(*q, False), at(*q, True), at(*p, True)], skin[2], out)


def jagged(rng, n, low, high, whole=()):
    """A broken round wall's corner heights, the corners in whole at the full height."""
    return [high if i in whole else float(rng.uniform(low, high)) for i in range(n)]


def pipe(m, p, q, r, k, n=8, ends=True):
    """A round pipe from p to q."""
    p, q = V(p), V(q)
    d = q - p
    length = float(np.linalg.norm(d))
    y = d / length
    x = np.cross(y, UP if abs(y[1]) < 0.95 else V((1, 0, 0)))
    x /= np.linalg.norm(x)
    c = Mesh()
    cylinder(c, 0, 0, r, 0, length, n, k, top=k if ends else None, bottom=k if ends else None)
    put(m, c, np.column_stack((x, y, np.cross(x, y))), p)


def timbers(m, rng, k, rect, count, length=(2.5, 5.5), t=0.24, tilt=12.0, y=0.3):
    """Burnt beams lying about a rectangle, some propped on what is under them."""
    x0, x1, z0, z1 = rect
    for _ in range(count):
        a, e, size = math.radians(rng.uniform(0, 360)), math.radians(rng.uniform(0, tilt)), rng.uniform(*length)
        p = V((rng.uniform(x0, x1), y * rng.uniform(0.3, 1.0), rng.uniform(z0, z1)))
        beam(m, p, p + size * V((math.cos(a) * math.cos(e), math.sin(e), math.sin(a) * math.cos(e))), k, t * rng.uniform(0.8, 1.2))


def soot(m, rng, c, out, w, h, k):
    """The tongue of soot over an opening whose head's middle is c on a wall face."""
    u, v, n = K.frame_of(out)
    c = V(c) + n * 0.03
    pts = [(-0.55, 0.0), (0.55, 0.0), (0.62, 0.3), (0.45, 0.62), (0.2, 1.0), (0.02, 0.74), (-0.22, 0.92), (-0.5, 0.5), (-0.6, 0.25)]
    poly(m, [c + u * a * w * rng.uniform(0.92, 1.08) + v * b * h * rng.uniform(0.85, 1.1) for a, b in pts], k, n)


def ground(m, k, x0, x1, z0, z1, y=0.06):
    poly(m, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], k, UP)


def box_walls(m, hx, hz, t, tops, skin, holes, rng, foot=-FOOT):
    """Four walls round a rectangle, their outer faces at hx and hz. tops and holes go front, right, back, left."""
    x, z = hx - t / 2, hz - t / 2
    runs = [((-hx, z), (hx, z)), ((x, hz - t), (x, -hz + t)), ((hx, -z), (-hx, -z)), ((-x, -hz + t), (-x, hz - t))]
    for (p, q), top, hole in zip(runs, tops, holes):
        wall(m, p, q, t, top, skin, hole, rng, foot=foot, ends=(True, True))


def low_ruin(md, name, hx, hz, t, skin, rubble, high=1.8, stone=None, timber=None, debris=8):
    """A walled building's wreck: its four walls broken down to stumps round a floor of rubble."""
    rng = seeded(name + "_wreck")
    for m, r in ((md.wreck, rng), (md.wreck_far, None)):
        box_walls(m, hx, hz, t, [worn_top(rng, length, high, 0.2, 2.0) for length in (2 * hx, 2 * (hz - t), 2 * hx, 2 * (hz - t))], skin, ((),) * 4, r)
        ground(m, AH, -hx + t, hx - t, -hz + t, hz - t)
    area = hx * hz
    heaps(md.wreck, rng, rubble, (-hx + 1.5, hx - 1.5, -hz + 1.5, hz - 1.5), int(4 + area / 10), (1.2, 2.6), (0.5, 1.5))
    heaps(md.wreck_far, rng, rubble, (-hx + 2, hx - 2, -hz + 2, hz - 2), 3, (2.0, 3.2), (0.8, 1.6))
    blocks(md.wreck, rng, stone or skin[0], (-hx - 1.5, hx + 1.5, -hz - 1.5, hz + 1.5), int(6 + area / 8), (0.6, 1.5), tilt=28)
    if timber is not None:
        timbers(md.wreck, rng, timber, (-hx + 1.5, hx - 1.5, -hz + 1.5, hz - 1.5), 6, y=0.9)
    md.debris += stones(rng, (-hx + 1, hx - 1, -hz + 1, hz - 1), stone or skin[0], debris)
    md.wreck_cols.append(col_box(-hx, hx, 0.0, 1.0, -hz, hz))


# ---- the burnt town

SILO_R, SILO_H, SILOS = 3.5, 30.0, (-7.0, 0.0, 7.0)


def burnt_elevator():
    """The town's concrete elevator, gutted: one silo whole under a scrap of its gallery, the middle one broken off short,
    the third split down its front with its grain burnt out over the ground."""
    rng = seeded("burnt_elevator")
    md = Model()
    levels = [(SILO_R, y) for y in (-FOOT, 3.0, 8.0, 13.0, 18.0, 23.0, 27.0, SILO_H)]
    for m, n in ((md.near, 14), (md.far, 7)):
        far = n == 7
        shell(m, SILOS[0], 0, levels, n, (CO, None, CD))
        poly(m, [(SILOS[0] + SILO_R * math.cos(a), SILO_H, SILO_R * math.sin(a)) for a in np.linspace(0, 2 * math.pi, n + 1)[:-1]], CD, UP)
        cylinder(m, SILOS[0], 0, SILO_R + 0.05, 24.4, 26.4, n, BD)
        tops = [15.5, 17.0, 21.5, 20.0, 16.5, 13.5, 14.2, 18.5, 23.0, 24.5, 22.0, 19.0, 17.5, 14.5]
        shell(m, SILOS[1], 0, levels, n, (CO, CS, CD), tops[::14 // n], t=0.35)
        tops = [29.0, 26.0, 21.0, 9.0, 10.5, 24.0, 27.5, 30.0, 30.0, 30.0, 28.5, 30.0, 30.0, 30.0]
        split = (lambda i, j: (i in (1, 2) and j < 3) or (i == 1 and j == 3)) if far else (lambda i, j: (i in (3, 4) and 0 < j < 4) or (i in (2, 5) and j in (1, 2)) or (i == 3 and j == 0))
        shell(m, SILOS[2], 0, levels, n, (CO, CS, CD), tops[::14 // n], split, t=0.35)
    n = md.near
    # What is left of the gallery on the whole silo, its floor hanging out over the gap.
    skin = (CO, CD, CD)
    for m, r in ((n, rng), (md.far, None)):
        wall(m, (-10.4, 2.9), (-1.8, 2.9), 0.3, [(0, 33.2), (3.0, 33.2), (3.1, 32.4), (5.6, 32.0), (7.0, 31.0), (8.6, 30.5)], skin, [lintel(1.0, 2.0, 31.0, 32.2)], None, foot=30.1, cap=0.05)
        wall(m, (-3.4, -2.9), (-10.4, -2.9), 0.3, [(0, 30.8), (2.0, 32.2), (3.2, 33.2), (7.0, 33.2)], skin, (), None, foot=30.1, cap=0.05)
        wall(m, (-10.25, -2.7), (-10.25, 2.7), 0.3, [(0, 33.2), (5.4, 33.2)], skin, [lintel(2.2, 3.2, 30.1, 32.2)], None, foot=30.1, cap=0.05)
        poly(m, [(-10.4, 30.1, -3.05), (-3.4, 30.1, -3.05), (-2.6, 30.1, -1.0), (-1.2, 30.1, 0.6), (-1.8, 30.1, 3.05), (-10.4, 30.1, 3.05)], CD, UP)
        poly(m, [(-10.4, 29.98, -3.05), (-3.4, 29.98, -3.05), (-2.6, 29.98, -1.0), (-1.2, 29.98, 0.6), (-1.8, 29.98, 3.05), (-10.4, 29.98, 3.05)], CD, -UP)
        poly(m, [(-10.4, 33.2, -3.05), (-7.2, 33.2, -3.05), (-6.4, 33.2, -0.4), (-7.6, 33.2, 1.2), (-7.2, 33.2, 3.05), (-10.4, 33.2, 3.05)], CD, UP)
    for z in (-1.6, 1.6):
        beam(n, (-6.0, 30.3, z), (1.4, 28.6 + 0.4 * z, z * 0.6), RD, 0.22)
    for x, z, h in ((-6.8, -2.0, 38.5), (-6.8, 2.0, 37.0), (-3.9, -2.0, 34.4), (-3.9, 2.0, 38.0)):
        beam(n, (x, 30.1, z), (x + 0.6, h, z + 0.2), RD, 0.24)
    for y in (33.6, 36.6):
        beam(n, (-6.6, y, -2.0), (-6.5, y, 2.0), RD, 0.18)
        beam(n, (-6.5, y, 2.1), (-3.5, y - 0.1, 2.1), RD, 0.18)
    beam(md.far, (-6.8, 30.1, -2.0), (-6.2, 38.5, -1.8), RD, 0.3)
    beam(md.far, (-3.9, 30.1, 2.0), (-3.3, 38.0, 2.2), RD, 0.3)
    # The loading spout, still hung from the whole silo, and the driveway shed's burnt frame beside it.
    pipe(n, (-9.8, 19.0, 2.2), (-13.6, 6.5, 4.8), 0.28, RD, 6)
    for x in (-16.0, -11.4):
        for z in (-4.0, 0.0, 4.0):
            beam(n, (x, -0.3, z), (x + rng.uniform(-0.3, 0.3), rng.uniform(2.0, 5.2), z + rng.uniform(-0.3, 0.3)), OC, 0.32)
    beam(n, (-16.0, 4.0, -4.2), (-11.4, 4.6, -4.0), OC, 0.28)
    ground(n, AH, -17.0, -10.6, -5.0, 5.0)
    timbers(n, rng, OC, (-15.5, -11.5, -4, 4), 7)
    heaps(n, rng, RT, (-15, -12, -3, 3), 3, (1.2, 2.0), (0.3, 0.7))
    A.heap(n, AH, 7.0, 5.0, 5.2, 3.0, rng, n=13, y=-0.1)
    A.heap(md.far, AH, 7.0, 5.0, 5.2, 3.0, rng, n=7, y=-0.1)
    heaps(n, rng, AH, (-1, 9, 4.5, 8.5), 5, (1.4, 2.8), (0.4, 1.0))
    blocks(n, rng, CO, (-4, 11, 4.2, 10), 13, (0.8, 2.4), tilt=30)
    blocks(n, rng, CD, (-5, 10, -9, -4.2), 8, (0.8, 2.2), tilt=30)
    growth(n, rng, (-10, 12, 5, 9), 0.09, 6, (0.9, 2.0), DG)
    md.cols += [col_cyl(SILOS[0], 0, SILO_R, -FOOT, SILO_H, 10), col_cyl(0, 0, SILO_R, -FOOT, 17.0, 10), col_cyl(SILOS[2], 0, SILO_R, -FOOT, 25.0, 10),
                col_box(-10.4, -2.5, SILO_H, 33.2, -3.05, 3.05)]
    rw = seeded("burnt_elevator_wreck")
    for m, n_, r in ((md.wreck, 14, rw), (md.wreck_far, 7, rw)):
        for x, (lo, hi) in zip(SILOS, ((3.0, 9.0), (1.0, 4.5), (2.0, 7.0))):
            shell(m, x, 0, levels[:4], n_, (CO, CS, CD), jagged(r, n_, lo, hi), t=0.4)
        heaps(m, r, AH, (-7, 7, -5, 7), 8 if n_ == 14 else 3, (2.0, 4.0), (0.8, 2.2))
    blocks(md.wreck, rw, CO, (-13, 13, -10, 11), 26, (1.0, 3.6), tilt=32)
    for at, R_ in (((-9.5, 1.2, 7.5), rot(20, 25, 12)), ((4.0, 1.4, 8.5), rot(-14, -30, 24))):
        part = Mesh()
        shell(part, 0, 0, [(SILO_R, 0.0), (SILO_R, 6.0)], 14, (CO, CS, CD), None, lambda i, j: i > 5, t=0.35)
        put(md.wreck, part, rot(rx=90) @ R_, at)
    md.debris += stones(rw, (-9, 9, -4, 5), CO, 9, (1.0, 2.4))
    md.wreck_cols += [col_cyl(x, 0, SILO_R, 0.0, h, 8) for x, h in zip(SILOS, (5.0, 2.5, 4.0))]
    return md


def burnt_crib():
    """The older timber elevator's remains: its cribbed bin walls charred down to a few metres, and the headhouse's frame
    leaning over them."""
    rng = seeded("burnt_crib")
    md = Model()
    skin = (OC, OC, GC)
    tops = ([(0, 7.5), (2, 6.8), (2.1, 5.2), (5, 4.0), (7, 2.4), (9.5, 3.0), (12, 4.6)], [(0, 4.4), (3, 6.4), (5, 5.8), (9.2, 8.6)],
            [(0, 8.8), (3, 8.0), (3.1, 6.2), (8, 5.0), (12, 6.6)], [(0, 6.4), (4, 3.4), (6, 2.8), (9.2, 7.2)])
    for m in (md.near, md.far):
        box_walls(m, 6.0, 5.0, 0.4, tops, skin, ([lintel(7.6, 10.4, 0.0, 2.2)], (), (), ()), None, foot=-0.6)
    n = md.near
    # The crib's stacked planks show as ledges.
    for y in np.arange(1.0, 7.0, 1.0):
        for z, x0, x1 in ((5.03, -6.0, -6.0 + max(0.0, (7.4 - y) * 1.1)), (-5.03, 6.0 - 1.4 * (8.8 - y), 6.0)):
            if x1 - x0 > 0.6:
                beam(n, (x0, y, z), (x1, y, z), GC, 0.14)
    wall(n, (0.0, -4.6), (0.0, 4.6), 0.3, [(0, 7.0), (3, 5.0), (4, 5.2), (6, 2.2), (9.2, 1.4)], skin, (), None, foot=0.0)
    frame, small = Mesh(), Mesh()
    H = 22.0
    legs = [(-2.6, -2.6, H), (2.6, -2.6, H - 3.0), (2.6, 2.6, 13.0), (-2.6, 2.6, H - 0.6)]
    for x, z, h in legs:
        beam(frame, (x, 0, z), (x, h, z), OC, 0.36)
        beam(small, (x, 0, z), (x, h, z), OC, 0.5)
    for y in (5.0, 9.0, 13.0, 17.0, 19.0, 21.4):
        for (ax, az, ah), (bx, bz, bh) in zip(legs, legs[1:] + legs[:1]):
            if y < min(ah, bh) and rng.uniform() < 0.85:
                beam(frame, (ax, y, az), (bx, y + rng.uniform(-0.1, 0.1), bz), OC, 0.26)
                beam(small, (ax, y, az), (bx, y, bz), OC, 0.4)
            if y + 4 < min(ah, bh) and rng.uniform() < 0.6:
                beam(frame, (ax, y, az), (bx, y + 4, bz), OC, 0.2)
    # A scrap of the headhouse's boards.
    wall(frame, (-2.7, -2.75), (-2.7, 2.75), 0.12, [(0, 21.4), (1.6, 21.0), (2.4, 18.6), (4.2, 17.4), (5.5, 18.8)], (GC, OC, OC), (), None, foot=15.0, cap=0.02)
    put(n, frame, rot(rz=6.0, rx=-3.0), (-1.0, 0.0, -0.6))
    put(md.far, small, rot(rz=6.0, rx=-3.0), (-1.0, 0.0, -0.6))
    ground(n, AH, -5.8, 5.8, -4.8, 4.8)
    timbers(n, rng, OC, (-6, 6, -4.5, 8), 18, (2.5, 6.5), 0.28, 24.0, 1.2)
    heaps(n, rng, AH, (-4.5, 4.5, -3.5, 6.5), 9, (1.4, 2.8), (0.5, 1.5))
    heaps(n, rng, RT, (1, 8, 3, 8), 3, (1.2, 2.2), (0.3, 0.7))
    growth(n, rng, (-7, 8, 5.4, 8.5), 0.08, 5, (0.8, 1.6), DG)
    md.cols += [col_box(-6, 6, -0.6, 5.0, -5, 5), col_box(-3.0, 3.0, 5.0, 20.0, -3.0, 3.0, rot(rz=6.0, rx=-3.0), (-1.0, 0.0, -0.6))]
    low_ruin(md, "burnt_crib", 6.0, 5.0, 0.4, skin, AH, 1.6, OC, OC, 0)
    rw = seeded("burnt_crib_fall")
    timbers(md.wreck, rw, OC, (-7, 7, -6, 7), 22, (3.0, 8.0), 0.34, 16.0, 1.5)
    timbers(md.wreck_far, rw, OC, (-6, 6, -5, 6), 6, (4.0, 8.0), 0.5, 12.0, 1.5)
    for _ in range(8):
        piece = Mesh()
        timbers(piece, rw, OC, (-5, 5, -4, 4), 1, (1.8, 3.2), 0.34)
        md.debris.append(piece)
    return md


def shop_holes(x, upper=(0, 1, 2), n=6):
    """One shop's openings from x along a front: two show windows, a door between, and arched windows over."""
    return [lintel(x + 0.8, x + 3.2, 0.7, 3.1), lintel(x + 3.55, x + 4.75, -0.02, 3.0), lintel(x + 5.1, x + 7.3, 0.7, 3.1)] + [arch(x + 1.1 + 2.4 * i, x + 2.2 + 2.4 * i, 4.7, 6.3, 0.5, n) for i in upper]


def burnt_store():
    """Two brick stores of the main street, 16 m: the left one's front stands to its cornice, the right one's is broken
    down over its windows. Behind the fronts are bare party walls and charred joists."""
    rng = seeded("burnt_store")
    md = Model()
    h = BAY / 2
    front = [(0, 8.4), (2.6, 8.4), (2.62, 9.4), (5.4, 9.4), (5.42, 8.4), (8.0, 8.4), (8.02, 7.6), (10.6, 7.3), (11.2, 5.4), (12.4, 4.2), (14.6, 4.0), (15.0, 5.8), (16, 6.6)]
    sides = {-h + 0.25: [(0, 8.2), (3, 7.9), (3.1, 7.2), (6.4, 7.0), (6.5, 6.3), (10, 5.4), (15.2, 5.6)], 0.0: [(0, 8.0), (2.4, 6.6), (4.4, 4.2), (7.0, 3.4), (9, 5.0), (12.0, 5.6), (15.2, 5.0)],
             h - 0.25: [(0, 6.4), (2, 5.2), (5, 5.8), (8, 3.8), (11, 2.2), (15.2, 3.4)]}
    back = [(0, 3.4), (2, 2.0), (5, 2.4), (8, 5.0), (10, 5.4), (12, 3.0), (16, 5.6)]
    for m, r in ((md.near, rng), (md.far, None)):
        wall(m, (-h, 7.7), (h, 7.7), 0.5, front, BRICK, shop_holes(0.0, n=6 if r else 2) + shop_holes(8.0, (0,), 6 if r else 2), None, foot=-FOOT, cap=0.05)
        for x, top in sides.items():
            wall(m, (x, 7.45), (x, -7.75), 0.45, top, (DB, DB, OB), (), None, foot=-FOOT, cap=0.05)
        wall(m, (h, -7.8), (-h, -7.8), 0.45, back, BRICK, [lintel(2.4, 3.6, -0.02, 2.2), lintel(9.0, 10.4, 1.2, 2.8), lintel(12.8, 14.0, -0.02, 2.2)], None, foot=-FOOT, cap=0.05)
    n = md.near
    for m in (n, md.far):
        obox(m, (-4.0, 8.0, 7.95), (0, 0, 1), -3.95, 3.95, -0.2, 0.2, 0.0, 0.35, DR)
        obox(m, (0.0, 3.55, 7.95), (0, 0, 1), -h, h, -0.16, 0.16, 0.0, 0.22, DR)
    for x in (-7.6, -4.6, -3.05, -0.35, 0.4, 3.4, 4.95, 7.65):
        beam(n, (x, 0.0, 8.0), (x, 3.4, 8.0), M["black"], 0.2)
    for x, top in ((-6.35, 6.8), (-3.95, 6.8), (-1.55, 6.8), (1.65, 6.8)):
        soot(n, rng, (x, top, 7.95), (0, 0, 1), 1.5, 1.4, SB)
        obox(n, (x, 4.62, 7.95), (0, 0, 1), -0.7, 0.7, -0.09, 0.09, 0.0, 0.18, DR)
    for x, w in ((-6.0, 2.6), (-1.8, 2.4), (2.0, 2.6)):
        soot(n, rng, (x, 3.75, 7.95), (0, 0, 1), w, 0.9, SB)
    for x, z, s in ((-7.52, 2.0, 1), (-7.52, -3.5, 1), (0.23, 3.4, 1), (-0.23, 5.4, -1)):
        soot(n, rng, (x, 1.4, z), (s, 0, 0), 4.0, 3.0, SB)
    ground(n, AH, -h + 0.4, h - 0.4, -7.5, 7.4)
    heaps(n, rng, BR, (-6, 6.5, -6, 5.5), 13, (1.2, 2.6), (0.5, 1.6))
    timbers(n, rng, OC, (-6.5, 6, -5.5, 5), 12, (3.0, 6.0), 0.24, 30.0, 1.5)
    # The upper floor's joists that still hang from the party walls.
    for z in (5.8, 4.6, 3.4, 1.6, 0.4):
        beam(n, (-7.6, 3.9, z), (-7.6 + rng.uniform(1.5, 7.2), 3.9 - rng.uniform(0.0, 1.8), z), OC, 0.22)
    heaps(n, rng, BR, (1.5, 7, 8.4, 9.4), 4, (0.9, 1.7), (0.4, 0.9))
    blocks(n, rng, OB, (0.5, 7.5, 8.2, 11.0), 9, (0.4, 1.1), tilt=26)
    growth(n, rng, (-7, 7, -7, 7), 0.1, 9, (0.7, 1.7), DG)
    md.cols += [wall_col((-h, 7.7), (h, 7.7), 0.5, 7.4), wall_col((h, -7.8), (-h, -7.8), 0.45, 3.4)] + [wall_col((x, 7.45), (x, -7.75), 0.45, y) for x, y in zip(sides, (6.4, 4.6, 3.8))]
    low_ruin(md, "burnt_store", h, 8.0, 0.5, BRICK, BR, 1.7, OB, OC)
    return md


def burnt_bank():
    """The bank on the corner: a sandstone box of one tall storey, two columns by its arched door and a gable over it. The
    roof is gone and the vault stands open to the sky."""
    rng = seeded("burnt_bank")
    md = Model()
    skin = (BS, BK, BS)
    tops = ([(0, 7.0), (2.0, 7.0), (2.02, 7.8), (6.5, 9.9), (11.0, 7.8), (11.02, 7.0), (13, 7.0)], [(0, 7.0), (3.4, 6.8), (3.6, 5.4), (7, 4.6), (7.2, 3.0), (11.6, 2.2)],
            [(0, 2.4), (3, 1.4), (6, 3.2), (8, 5.0), (13, 5.6)], [(0, 5.8), (4, 6.8), (11.6, 7.0)])
    for m, k in ((md.near, 8), (md.far, 3)):
        lights = lambda *at: [arch(s, s + 1.5, 1.6, 4.4, 0.75, k) for s in at]
        box_walls(m, 6.5, 6.5, 0.7, tops, skin, ([arch(5.2, 7.8, 0.45, 3.6, 1.3, k)] + lights(1.4, 10.1), lights(1.4), [lintel(9.0, 10.2, 0.0, 2.4)], lights(1.6, 5.0, 8.4)), None)
        for x in (-2.3, 2.3):
            A.frustum(m, x, 7.1, 0.5, 0.42, 0.5, 6.2, 12 if m is md.near else 6, BS)
            box(m, x - 0.65, x + 0.65, 0.0, 0.5, 6.5, 7.75, BS)
            box(m, x - 0.62, x + 0.62, 6.2, 6.6, 6.5, 7.72, BS, bottom=True)
        box(m, -3.1, 3.1, 6.6, 7.1, 6.5, 7.75, BS, bottom=True)
        # The vault, its door hanging.
        box(m, 1.6, 5.2, 0.0, 3.0, -4.6, -1.4, DB)
        obox(m, (0.2, 1.4, -1.2), (0.9, 0, 0.5), -0.8, 0.8, -1.2, 1.2, -0.12, 0.12, RD)
    n = md.near
    face_on(n, (1.6, 1.4, -3.0), (-1, 0, 0), -0.8, 0.8, -1.2, 1.2, HO, lift=0.02)
    for i in range(3):
        box(n, -2.0, 2.0, 0.15 * i, 0.15 * (i + 1), 7.5, 8.9 - 0.35 * i, BS)
    for y in (0.6, 6.9):
        obox(n, (0, y, 6.5), (0, 0, 1), -6.55, 6.55 if y < 1 else -2.9, -0.14, 0.14, 0.0, 0.16, BS)
        obox(n, (-6.5, y, 0), (-1, 0, 0), -6.5, 6.5 if y < 1 else 1.5, -0.14, 0.14, 0.0, 0.16, BS)
    for x in (-4.35, 4.35):
        soot(n, rng, (x, 5.2, 6.5), (0, 0, 1), 1.8, 1.5, BK)
    for z in (-4.0, -0.6, 2.8):
        soot(n, rng, (-6.5, 5.2, z), (-1, 0, 0), 1.8, 1.5, BK)
    ground(n, AH, -5.9, 5.9, -5.9, 5.9)
    heaps(n, rng, AH, (-4.5, 4.5, -4.5, 4.5), 8, (1.2, 2.4), (0.4, 1.2))
    timbers(n, rng, OC, (-4.5, 3, -4.5, 4.5), 9, (3.0, 6.5), 0.28, 30.0, 1.6)
    blocks(n, rng, BS, (5.5, 9.0, -6.5, 1.0), 12, (0.6, 1.5), tilt=26)
    blocks(n, rng, BS, (-1, 6, -9, -6.8), 7, (0.5, 1.3), tilt=26)
    growth(n, rng, (-6, 9, -8, 6), 0.1, 7, (0.7, 1.6), DG)
    md.cols += [col_box(-6.5, 6.5, -FOOT, 7.0, 5.8, 7.6), col_box(-6.5, -5.8, -FOOT, 6.4, -6.5, 5.8), col_box(5.8, 6.5, -FOOT, 5.0, -2.0, 5.8), col_box(-6.5, 6.5, -FOOT, 3.0, -6.5, -5.8), col_box(1.6, 5.2, 0, 3.0, -4.6, -1.4)]
    low_ruin(md, "burnt_bank", 6.5, 6.5, 0.7, skin, AH, 2.0, BS, OC)
    for m in (md.wreck, md.wreck_far):
        box(m, 1.6, 5.2, 0.0, 2.2, -4.6, -1.4, DB)
    return md


def burnt_house():
    """A house's remains: its cellar walls, the brick chimney with its hearth open on two floors, a few charred posts, the
    porch steps and the stove."""
    rng = seeded("burnt_house")
    md = Model()
    skin = (SS, SK, SS)
    for m in (md.near, md.far):
        box_walls(m, 5.0, 4.2, 0.5, ([(0, 0.7), (5, 0.6), (10, 0.7)], [(0, 0.7), (3, 0.3), (7.4, 0.6)], [(0, 0.6), (6, 0.7), (10, 0.5)], [(0, 0.5), (7.4, 0.7)]), skin, ((),) * 4, None, foot=-0.8)
        S.frustum_rect(m, 1.15, 0.75, 1.0, 0.65, -0.5, 3.4, OB, 1.2, -2.4)
        S.frustum_rect(m, 1.0, 0.65, 0.55, 0.5, 3.4, 4.6, OB, 1.2, -2.4)
        S.frustum_rect(m, 0.55, 0.5, 0.52, 0.47, 4.6, 7.8, OB, 1.2, -2.4, top=HO)
    n = md.near
    box(n, 0.55, 1.85, 7.35, 7.65, -3.0, -1.8, OB, bottom=True)
    face_on(n, (1.2, 0.9, -1.68), (0, 0, 1), -0.6, 0.6, -0.6, 0.55, HO, lift=0.05)
    face_on(n, (1.2, 3.0, -1.72), (0, 0, 1), -0.4, 0.4, -0.45, 0.35, HO, lift=0.05)
    soot(n, rng, (1.2, 1.5, -1.65), (0, 0, 1), 1.5, 1.2, SB)
    ground(n, AH, -4.7, 4.7, -3.9, 3.9, 0.12)
    for x, z, h in ((-4.7, 3.9, 3.6), (-4.7, -3.9, 2.4), (4.7, 3.9, 1.6), (0.2, 3.9, 2.8), (4.7, -3.9, 4.2), (-4.7, 0.4, 1.5)):
        beam(n, (x, 0.3, z), (x + rng.uniform(-0.3, 0.3), h, z + rng.uniform(-0.3, 0.3)), OC, 0.24)
        beam(md.far, (x, 0.3, z), (x, h, z), OC, 0.3)
    beam(n, (-4.7, 2.7, 3.9), (0.2, 2.6, 3.9), OC, 0.2)
    timbers(n, rng, OC, (-4, 3.5, -3, 3.5), 11, (2.0, 5.0), 0.2, 20.0, 0.8)
    heaps(n, rng, AH, (-3.5, 3.5, -2.5, 3), 6, (0.9, 1.8), (0.35, 0.8))
    heaps(n, rng, BR, (0, 3, -1.5, 0), 2, (0.8, 1.3), (0.4, 0.7))
    for i in range(3):
        box(n, -2.6, -0.8, 0.0, 0.6 - 0.2 * i, 4.2 + 0.35 * i, 4.55 + 0.35 * i, SS)
    box(n, -3.0, -2.0, 0.15, 0.95, -2.4, -1.7, M["black"])
    pipe(n, (-2.5, 0.95, -2.1), (-2.2, 2.2, -2.0), 0.09, M["black"], 6)
    # The yard's tree, burnt to its limbs.
    trunk = V((7.4, 0.0, 1.5))
    beam(n, trunk - UP * 0.4, trunk + V((0.2, 3.6, 0.1)), OC, 0.45)
    for a, y, reach, up in ((20, 2.6, 2.0, 1.8), (140, 3.0, 1.8, 2.2), (250, 3.4, 2.2, 1.6), (320, 3.5, 1.0, 2.6)):
        p, d = trunk + V((0.15, y, 0.1)), V((math.cos(math.radians(a)), 0, math.sin(math.radians(a))))
        beam(n, p, p + d * reach + UP * up, OC, 0.2)
        beam(n, p + d * reach * 0.6 + UP * up * 0.6, p + d * reach * 1.1 + UP * up * 0.7 + V((d[2], 0.4, -d[0])) * 0.8, OC, 0.1)
    beam(md.far, trunk - UP * 0.4, trunk + V((0.2, 5.4, 0.1)), OC, 0.4)
    growth(n, rng, (-6, 7, 4.4, 6.5), 0.08, 5, (0.7, 1.5), DG)
    md.cols += [col_box(-5, 5, -0.8, 0.6, -4.2, 4.2), col_box(0.05, 2.35, 0.0, 4.0, -3.15, -1.65), col_box(0.6, 1.8, 4.0, 7.8, -2.95, -1.85), col_cyl(7.5, 1.5, 0.35, 0.0, 4.0, 6)]
    low_ruin(md, "burnt_house", 5.0, 4.2, 0.5, skin, AH, 0.6, SS, OC, 3)
    rw = seeded("burnt_house_fall")
    for m in (md.wreck, md.wreck_far):
        S.frustum_rect(m, 1.15, 0.75, 1.1, 0.7, -0.5, 1.4, OB, 1.2, -2.4, top=SB)
    heaps(md.wreck, rw, BR, (0, 5, -2.5, 0.5), 5, (0.9, 1.7), (0.4, 1.0))
    md.debris += stones(rw, (-1, 3, -3, 0), OB, 4, (0.5, 1.1))
    return md


def burnt_church():
    """The board church, burnt to its frame: a row of charred rafters standing like ribs over the sills, and the bell
    tower's posts with the bell still hung in them."""
    rng = seeded("burnt_church")
    md = Model()
    hx, z0, z1 = 4.6, -10.0, 6.5
    for m in (md.near, md.far):
        for p, q, top in (((-hx, z1), (hx, z1), [(0, 0.8), (3.4, 0.7), (3.42, 0.35), (5.8, 0.35), (5.82, 0.7), (9.2, 0.8)]), ((hx, z1), (hx, z0), [(0, 0.8), (6, 0.5), (16.5, 0.7)]),
                          ((hx, z0), (-hx, z0), [(0, 0.7), (9.2, 0.7)]), ((-hx, z0), (-hx, z1), [(0, 0.7), (8, 0.6), (16.5, 0.8)])):
            wall(m, p, q, 0.55, top, (SS, SK, SS), (), None, foot=-0.8)
    n = md.near
    ground(n, AH, -hx + 0.2, hx - 0.2, z0 + 0.2, z1 - 0.2, 0.15)
    eave, ridge = 4.6, 9.4
    # Each rib as (z, how much of its left and of its right rafter stands).
    for z, a, b in ((5.9, 1.0, 1.0), (3.7, 1.0, 1.0), (1.5, 1.0, 1.0), (-0.7, 1.0, 0.55), (-2.9, 1.0, 1.0), (-5.1, 0.5, 0.9), (-7.3, 0.0, 0.4), (-9.6, 0.7, 0.0)):
        for s, share in ((-1, a), (1, b)):
            post, foot = V((s * hx, 0.6, z)), V((s * hx, eave, z))
            up = foot + (V((0.0, ridge, z)) - foot) * share
            for m, t in ((n, 0.28), (md.far, 0.42)):
                beam(m, post, foot if share > 0 else post + UP * 2.2, OC, t)
                if share > 0:
                    beam(m, foot, up, OC, t * 0.9)
        if a == b == 1.0:
            beam(n, (-2.3, 7.0, z), (2.3, 7.0, z), OC, 0.2)
    for s, zs in ((-1, (6.0, -4.4)), (1, (6.0, -1.0))):
        for m in (n, md.far):
            beam(m, (s * hx, eave, zs[0]), (s * hx, eave - 0.1, zs[1]), OC, 0.3)
    beam(n, (0, ridge, 6.2), (0, ridge - 0.1, 1.2), OC, 0.24)
    for s, y, a, b in ((-1, 6.2, 6.0, 0.8), (1, 6.2, 6.0, 1.2), (-1, 7.8, 6.0, 2.6), (1, 5.4, 4.0, -3.4)):
        x = s * hx * (ridge - y) / (ridge - eave)
        beam(n, (x, y + 0.2, a), (x, y + 0.2, b), OC, 0.14)
    # The tower: four posts, girts and braces, boards on its foot, and what is left of the spire.
    tz, r, H = 8.6, 1.9, 12.5
    posts = [(-r, tz - r), (r, tz - r), (r, tz + r), (-r, tz + r)]
    for m, t in ((n, 0.32), (md.far, 0.45)):
        for (x, z), h in zip(posts, (H, H, H, H - 1.6)):
            beam(m, (x, -0.4, z), (x, h, z), OC, t)
        for y in (4.0, 8.0, 9.6, H - 0.2):
            for (ax, az), (bx, bz) in zip(posts, posts[1:] + posts[:1]):
                if y < H - 1.6 or (ax, az) != posts[3] and (bx, bz) != posts[3]:
                    beam(m, (ax, y, az), (bx, y, bz), OC, t * 0.75)
        apex = V((0.1, 18.6, tz - 0.1))
        for (x, z), f in zip(posts, (0.95, 0.95, 0.6, 0.0)):
            if f:
                beam(m, (x, H - 0.2, z), V((x, H - 0.2, z)) * (1 - f) + apex * f, OC, t * 0.7)
        for (p, q), top in zip((((-r, tz + r), (r, tz + r)), ((r, tz + r), (r, tz - r)), ((-r, tz - r), (-r, tz + r))),
                               ([(0, 5.6), (1.0, 4.2), (2.0, 3.6), (3.8, 2.6)], [(0, 2.4), (1.8, 3.8), (3.8, 2.0)], [(0, 6.4), (1.6, 7.2), (2.4, 5.0), (3.8, 6.0)])):
            wall(m, p, q, 0.12, top, (GC, OC, OC), [arch(1.2, 2.6, 0.0, 2.4, 0.7, 6)] if p[1] == q[1] else (), None, foot=0.0, cap=0.02)
    for (ax, az), (bx, bz) in zip(posts[:3], posts[1:]):
        beam(n, (ax, 4.0, az), (bx, 8.0, bz), OC, 0.18)
    beam(n, (-r, 10.9, tz), (r, 10.9, tz), OC, 0.26)
    R.bell(n, 0.0, 10.7, tz, 0.6)
    timbers(n, rng, OC, (-3.8, 3.8, -9, 5), 20, (2.5, 6.0), 0.22, 22.0, 1.0)
    heaps(n, rng, AH, (-3.5, 3.5, -8.5, 5), 9, (1.0, 2.2), (0.35, 0.9))
    heaps(n, rng, GC, (-3, 3, -9, 2), 4, (1.0, 1.8), (0.3, 0.6))
    growth(n, rng, (-7, 7, -11, 11), 0.08, 8, (0.8, 1.7), DG)
    md.cols += [col_box(-hx, hx, -0.8, 0.7, z0, z1), col_box(-hx - 0.2, hx + 0.2, 0.7, 7.6, -3.2, z1), col_box(-r, r, 0.0, H, tz - r, tz + r)]
    rw = seeded("burnt_church_wreck")
    for m in (md.wreck, md.wreck_far):
        for p, q in (((-hx, z1), (hx, z1)), ((hx, z1), (hx, z0)), ((hx, z0), (-hx, z0)), ((-hx, z0), (-hx, z1))):
            length = math.hypot(q[0] - p[0], q[1] - p[1])
            wall(m, p, q, 0.55, worn_top(rw, length, 0.7, 0.1, 3.0), (SS, SK, SS), (), None, foot=-0.4)
        ground(m, AH, -hx + 0.2, hx - 0.2, z0 + 0.2, z1 - 0.2, 0.15)
    timbers(md.wreck, rw, OC, (-5, 5, -9, 10), 34, (2.5, 6.5), 0.28, 16.0, 1.2)
    timbers(md.wreck_far, rw, OC, (-4, 4, -8, 9), 10, (3.0, 6.5), 0.42, 12.0, 1.0)
    heaps(md.wreck, rw, AH, (-4, 4, -8, 9), 9, (1.2, 2.4), (0.4, 1.1))
    for _ in range(9):
        piece = Mesh()
        timbers(piece, rw, OC, (-4, 4, -8, 9), 1, (1.6, 3.0), 0.3)
        md.debris.append(piece)
    md.wreck_cols.append(col_box(-hx, hx, 0.0, 0.8, z0, z1))
    return md


TANK_FOOT, TANK_TOP, TANK_R = 17.0, 23.0, 3.3


def tank_body(m, far=False):
    """The water tower as it stood, before its lean."""
    n = 7 if far else 14
    legs = [(sx, sz) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    at = lambda s, y: V((s[0] * (3.4 - 0.065 * y), y, s[1] * (3.4 - 0.065 * y)))
    t = 0.42 if far else 0.3
    for s in legs:
        beam(m, at(s, -0.4), at(s, TANK_FOOT), RD, t)
    for i, y in enumerate((5.5, 11.0, TANK_FOOT - 0.2)):
        for a, b in zip(legs, legs[1:] + legs[:1]):
            beam(m, at(a, y), at(b, y), RD, t * 0.6)
            if not far and not (i == 1 and a == legs[2]):
                beam(m, at(a, y - 5.3), at(b, y), RD, 0.1)
                beam(m, at(b, y - 5.3), at(a, y), RD, 0.1)
    lost = lambda i, j: (i in (1, 2) and j == 1) if far else (i in (3, 4) and j == 1) or (i == 3 and j == 0)
    shell(m, 0, 0, [(TANK_R, y) for y in (TANK_FOOT, 20.0, TANK_TOP)], n, (RL, RD, RD), None, lost, t=0.08)
    ring = [(math.cos(2 * math.pi * i / n), math.sin(2 * math.pi * i / n)) for i in range(n)]
    A.frustum(m, 0, 0, 0.5, TANK_R, 15.4, TANK_FOOT, n, RD)
    # The roof, a third of its plates blown off.
    for i in range(n):
        if i in ((1, 2) if far else (2, 3, 4, 5, 9)):
            continue
        (ax, az), (bx, bz) = ring[i], ring[(i + 1) % n]
        e = TANK_R + 0.25
        for s, o in ((0.0, UP), (-0.06, -UP)):
            poly(m, [(ax * e, TANK_TOP + s, az * e), (bx * e, TANK_TOP + s, bz * e), (0, TANK_TOP + 2.0 + s, 0)], RT, o)
    if not far:
        cylinder(m, 0, 0, 0.28, 0.0, 15.6, 8, RD)
        for i in range(n):
            if i not in (3, 4, 5, 10):
                (ax, az), (bx, bz) = ring[i], ring[(i + 1) % n]
                e = TANK_R + 0.8
                poly(m, [(ax * TANK_R, TANK_FOOT + 0.1, az * TANK_R), (bx * TANK_R, TANK_FOOT + 0.1, bz * TANK_R), (bx * e, TANK_FOOT + 0.1, bz * e), (ax * e, TANK_FOOT + 0.1, az * e)], RD, UP)
                beam(m, (ax * e, TANK_FOOT + 0.1, az * e), (ax * e, TANK_FOOT + 1.1, az * e), RD, 0.07)
                beam(m, (ax * e, TANK_FOOT + 1.1, az * e), (bx * e, TANK_FOOT + 1.1, bz * e), RD, 0.07)


def burnt_tank():
    """The town's water tower on four legs, rusted, leaning, its roof half gone. Its wreck lies along +X, the way it falls."""
    rng = seeded("burnt_tank")
    md = Model()
    lean = rot(rz=-3.0, rx=1.5)
    for m, far in ((md.near, False), (md.far, True)):
        part = Mesh()
        tank_body(part, far)
        put(m, part, lean)
    n = md.near
    for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        box(n, sx * 3.4 - 0.6, sx * 3.4 + 0.6, -0.5, 0.4, sz * 3.4 - 0.6, sz * 3.4 + 0.6, CO)
    growth(n, rng, (-5, 5, -5, 5), 0.08, 6, (0.8, 1.7), DG)
    legs = col_box(-3.0, 3.0, 0.0, TANK_FOOT - 1.5, -3.0, 3.0, lean)
    md.cols += [legs, K.moved(col_cyl(0, 0, TANK_R, TANK_FOOT - 1.5, TANK_TOP + 1.5, 8), lean)]
    rw = seeded("burnt_tank_wreck")
    for m, far in ((md.wreck, False), (md.wreck_far, True)):
        part = Mesh()
        shell(part, 0, 0, [(TANK_R, 0.0), (TANK_R * 0.92, 2.6), (TANK_R * 0.8, 5.0)], 7 if far else 14, (RL, RD, RD), None, lambda i, j: i % 6 == 1 and j == 1, t=0.1)
        put(m, A.lay(part, rot(rz=-82, ry=8), sink=0.6), None, (17.5, 0.0, 0.6))
        for s in (-1, 1):
            for z in (-1, 1):
                beam(m, (1.2 + 1.5 * s, 0.3, z * 3.2), (17.0, 0.5 + 0.5 * s, z * 2.0 + s), RD, 0.34)
        if not far:
            for x in (5.0, 10.0, 14.5):
                beam(m, (x, 0.4, -2.9), (x + 1.0, 0.9, 2.6), RD, 0.2)
            pipe(m, (2.0, 0.3, 0.4), (14.0, 0.3, 1.6), 0.28, RD)
            for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                box(m, sx * 3.4 - 0.6, sx * 3.4 + 0.6, -0.5, 0.4, sz * 3.4 - 0.6, sz * 3.4 + 0.6, CO)
            heaps(m, rw, RT, (18, 25, -4, 5), 4, (1.0, 2.0), (0.3, 0.7))
    for _ in range(5):
        piece = Mesh()
        x, z = rw.uniform(14, 22), rw.uniform(-3, 3)
        box(piece, x - 0.9, x + 0.9, 0.2, 0.32, z - 0.7, z + 0.7, RL, bottom=True)
        md.debris.append(piece)
    md.wreck_cols.append(col_box(14.5, 23.5, 0.0, 4.0, -3.4, 4.4))
    return md


def burnt_street():
    """A bay of the main street, 16 m: a worn dirt road between what is left of two boardwalks, the grass coming in."""
    rng = seeded("burnt_street")
    md = Model()
    h, y = BAY / 2, 0.12
    ground(md.far, DU, -h, h, -4.6, 4.6, y)
    xs = np.linspace(-h, h, 9)
    edge = {s: [s * 4.6] + [s * rng.uniform(3.9, 5.2) for _ in xs[1:-1]] + [s * 4.6] for s in (-1, 1)}
    for i, (a, b) in enumerate(zip(xs, xs[1:])):
        poly(md.near, [(a, y, 0), (b, y, 0), (b, y, edge[1][i + 1]), (a, y, edge[1][i])], DU, UP)
        poly(md.near, [(a, y, 0), (b, y, 0), (b, y, edge[-1][i + 1]), (a, y, edge[-1][i])], DU, UP)
        for s in (-1, 1):
            poly(md.near, [(a, y, edge[s][i]), (b, y, edge[s][i + 1]), (b, -0.25, edge[s][i + 1] + s * 0.8), (a, -0.25, edge[s][i] + s * 0.8)], DG, (0, 1, s))
    for s in (-1, 1):
        x = -h
        while x < h - 0.3:
            if rng.uniform() < 0.72:
                box(md.near, x + 0.02, x + 0.34, 0.1, 0.3 + rng.uniform(-0.04, 0.03), *sorted((s * 6.0, s * (7.6 + rng.uniform(-0.5, 0.1)))), GC if rng.uniform() < 0.6 else OC)
            x += 0.36
        for a, b in ((-h, -3.0), (0.5, 6.0)):
            box(md.far, a, b, 0.1, 0.3, *sorted((s * 6.0, s * 7.6)), GC)
        beam(md.near, (-4.0, -0.2, s * 5.7), (-4.0, 1.1, s * 5.7), GC, 0.14)
        beam(md.near, (-1.6, -0.2, s * 5.7), (-1.5, 1.0, s * 5.7), GC, 0.14)
        beam(md.near, (-4.1, 1.05, s * 5.7), (-1.4, 0.95, s * 5.7), GC, 0.1)
    growth(md.near, rng, (-h, h, -4.4, 4.4), y + 0.03, 9, (0.6, 1.8), DG)
    md.cols.append(col_box(-h, h, -0.4, y, -4.6, 4.6))
    return md


# ---- the ironworks

def iron_furnace():
    """The blast furnace: a brick hearth, a rusted casing on iron columns, the charging top with its gas pipe slanting down
    to the dust catcher, and the skip's incline broken in the middle."""
    rng = seeded("iron_furnace")
    md = Model()
    for m, n in ((md.near, 16), (md.far, 8)):
        far = n == 8
        tuyere = None if far else (lambda i, j: i % 4 == 0 and j == 0)
        shell(m, 0, 0, [(4.4, -FOOT), (4.4, 2.4), (4.2, 4.2)], n, (OB, SB, DB), None, tuyere, t=0.9)
        cylinder(m, 0, 0, 3.4, -0.5, 4.2, n, SB)
        poly(m, [(4.2 * math.cos(a), 4.2, 4.2 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, n + 1)[:-1]], DB, UP)
        A.frustum(m, 0, 0, 2.7, 3.9, 4.2, 8.6, n, SB)
        levels = [(4.1, 8.6), (3.95, 12.0), (3.6, 15.5), (3.2, 19.0), (2.8, 22.0)]
        holed = (lambda i, j: False) if far else (lambda i, j: (i, j) in ((3, 1), (4, 1), (4, 2), (11, 0)))
        shell(m, 0, 0, levels, n, (RP, SB, RD), None, holed, t=0.12)
        for r, y in ((4.3, 8.5), (3.75, 14.0), (3.0, 20.6)):
            cylinder(m, 0, 0, r, y, y + 0.35, n, RD)
        for i in range(n // 2):
            a = 4 * math.pi * (i + 0.5) / n
            beam(m, (4.3 * math.cos(a), 0.0, 4.3 * math.sin(a)), (4.1 * math.cos(a), 8.6, 4.1 * math.sin(a)), RD, 0.42)
        # The top: a platform, the hopper and the bleeder pipes.
        cylinder(m, 0, 0, 4.6, 22.0, 22.25, n, RD, top=RD, bottom=RD)
        A.frustum(m, 0, 0, 1.6, 2.6, 22.25, 25.0, n, RP, top=HO)
        pipe(m, (2.2, 22.2, 1.0), (2.2, 28.4, 1.0), 0.65, RP, n // 2)
        pipe(m, (2.2, 28.0, 1.0), (11.0, 14.6, 4.6), 0.8, RP, n // 2)
        # The dust catcher on its legs.
        cylinder(m, 11.0, 4.6, 2.5, 5.0, 12.4, n, RP)
        A.frustum(m, 11.0, 4.6, 2.5, 0.8, 12.4, 14.8, n, RD, top=RD)
        A.frustum(m, 11.0, 4.6, 0.6, 2.5, 2.6, 5.0, n, RD)
        for s, z in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            beam(m, (11.0 + 1.9 * s, -0.3, 4.6 + 1.9 * z), (11.0 + 1.75 * s, 6.0, 4.6 + 1.75 * z), RD, 0.35)
        # The skip's incline from the stock pit: its foot and its head stand, the middle lies on the ground.
        low, high = V((-21.0, 0.6, 0.0)), V((-3.2, 24.0, 0.0))
        at = lambda f: low + (high - low) * f
        for a, b in ((0.0, 0.42), (0.68, 1.0)):
            if far:
                for z in (-1.0, 1.0):
                    for up in (0.0, 1.4):
                        beam(m, at(a) + V((0, up, z)), at(b) + V((0, up, z)), RD, 0.35)
            else:
                A.truss_run(m, at(a), at(b), 2.0, 1.5, RD, 2.4, 0.16)
        A.tower_bent(m, (-14.2, 0.0), (0, 0, 1), 8.8, 1.1, RD, 0.3, feet=False)
    n = md.near
    for i in range(16):
        if i in (2, 3, 8, 13):
            continue
        a, b = 2 * math.pi * i / 16, 2 * math.pi * (i + 1) / 16
        p, q = (V((4.5 * math.cos(t), 22.25, 4.5 * math.sin(t))) for t in (a, b))
        beam(n, p, p + UP * 1.1, RD, 0.08)
        beam(n, p + UP * 1.1, q + UP * 1.1, RD, 0.08)
    # The charging sheave's frame over the top, and the bustle pipe with the tuyere stocks down to the hearth.
    for z in (-1.3, 1.3):
        beam(n, (-2.6, 22.2, z), (-0.4, 28.6, z), RD, 0.26)
        beam(n, (2.0, 22.2, z), (-0.4, 28.6, z), RD, 0.26)
    beam(n, (-0.4, 28.6, -1.3), (-0.4, 28.6, 1.3), RD, 0.3)
    K.spoked(n, (-0.4, 28.6, 0.0), 0.9, RD, 12, 6, 0.14)
    ring = [V((5.2 * math.cos(2 * math.pi * i / 12), 6.4, 5.2 * math.sin(2 * math.pi * i / 12))) for i in range(12)]
    for i in range(12):
        if i not in (7, 8):
            pipe(n, ring[i], ring[(i + 1) % 12], 0.42, RP, 6)
        if i % 2 == 0 and i != 8:
            pipe(n, ring[i] - UP * 0.3, ring[i] * 0.78 * V((1, 0, 1)) + UP * 3.0, 0.2, RD, 6)
    fallen = Mesh()
    A.truss_run(fallen, (0, 0, 0), (7.0, 0, 0), 2.0, 1.5, RD, 2.4, 0.16)
    put(n, A.lay(fallen, rot(6, 24, 9)), None, (-12.0, 0.0, 2.4))
    ground(n, SL, -6.5, 14.5, -6.0, 8.0, 0.05)
    heaps(n, rng, SL, (-6, 8, 4.5, 8), 6, (1.2, 2.4), (0.4, 1.0))
    heaps(n, rng, BR, (-5.5, 5, -7, -4.6), 5, (1.0, 2.0), (0.4, 1.0))
    blocks(n, rng, OB, (-6, 7, 4.8, 9), 9, (0.5, 1.2), tilt=26)
    fringe(n, rng, (4.4, 0.6), (-4.4, 0.6), (0, 1), 4.3, None, (0.3, 1.2), 0.0)
    growth(n, rng, (-7, 14, -6.5, 8.5), 0.09, 14, (0.8, 2.0), SO)
    md.cols += [col_cyl(0, 0, 4.4, -FOOT, 12.0, 10), col_cyl(0, 0, 3.8, 12.0, 25.0, 8), col_cyl(11.0, 4.6, 2.5, 0.0, 14.5, 8),
                col_box(-1.0, 1.0, 0.0, 12.0, -1.0, 1.0, rot(rz=-37.3), (-21.0, 0.6, 0.0)), K.moved(col_box(-0.8, 0.8, -8.0, 8.0, -0.8, 0.8), rot(rz=33.3), (6.6, 21.4, 2.8))]
    rw = seeded("iron_furnace_wreck")
    for m, n_ in ((md.wreck, 16), (md.wreck_far, 8)):
        shell(m, 0, 0, [(4.4, -FOOT), (4.4, 2.4), (4.2, 4.2)], n_, (OB, SB, DB), jagged(rw, n_, 1.4, 4.2), t=0.9)
        A.heap(m, BR, 0, 0, 4.2, 3.0, rw, n=10, y=0.2)
        part = Mesh()
        shell(part, 0, 0, [(4.1, 0.0), (3.6, 6.0), (2.8, 12.5)], n_, (RP, SB, RD), None, lambda i, j: i % 7 == 2, t=0.12)
        put(m, A.lay(part, rot(rz=-78, ry=28), sink=0.9), None, (5.0, 0.0, -4.0))
        part = Mesh()
        cylinder(part, 0, 0, 2.5, 0, 7.4, n_, RP, top=RD, bottom=RD)
        put(m, A.lay(part, rot(rz=84, ry=-20), sink=0.5), None, (15.0, 0.0, 7.0))
        pipe(m, (3.0, 0.7, 6.0), (13.0, 1.0, 10.5), 0.8, RP, n_ // 2)
    fallen = Mesh()
    A.truss_run(fallen, (0, 0, 0), (13.0, 0, 0), 2.0, 1.5, RD, 2.4, 0.16)
    put(md.wreck, A.lay(fallen, rot(8, 12, 3)), None, (-20.0, 0.0, 0.0))
    heaps(md.wreck, rw, BR, (-6, 7, -6, 6), 9, (1.4, 3.0), (0.6, 1.6))
    blocks(md.wreck, rw, OB, (-8, 9, -8, 9), 14, (0.5, 1.4), tilt=28)
    md.debris += stones(rw, (-4, 4, -4, 4), OB, 5, (0.6, 1.3)) + stones(rw, (-3, 5, -4, 4), RP, 5, (0.9, 2.0))
    md.wreck_cols += [col_cyl(0, 0, 4.4, 0.0, 2.6, 8), col_box(4.0, 15.0, 0.0, 5.0, -10.0, -1.0)]
    return md


def iron_stack():
    """The first furnace, a square stone stack with a deep casting arch on each side, a brick throat broken off over it and
    the wood creeping up its ledges."""
    rng = seeded("iron_stack")
    md = Model()
    r = 5.6
    for m in (md.near, md.far):
        far = m is md.far
        side = 2 * (r - 2.0)
        holes = [[arch(3.6, 7.6, 0.0, 2.6, 2.0, 5 if far else 10)], [arch(side / 2 - 1.8, side / 2 + 1.8, 0.0, 2.4, 1.8, 5 if far else 8)]] * 2
        box_walls(m, r, r, 2.0, ([(0, 6.0), (2 * r, 6.0)], [(0, 6.0), (side, 6.0)]) * 2, STACK, holes, None)
        box(m, -2.9, 2.9, 0.0, 6.0, -2.9, 2.9, SK, top=False)
        S.frustum_rect(m, r - 0.25, r - 0.25, 4.0, 4.0, 5.95, 13.0, SS)
        poly(m, [(-4, 13.0, -4), (4, 13.0, -4), (4, 13.0, 4), (-4, 13.0, 4)], SS, UP)
        shell(m, 0, 0, [(2.7, 13.0), (2.5, 14.6), (2.4, 16.4)], 7 if far else 14, (OB, SB, DB), [16.4, 16.2, 15.6, 14.2, 13.5, 13.8, 15.2, 16.4, 16.4, 16.0, 14.8, 15.6, 16.4, 16.4][::2 if far else 1], t=0.5)
    n = md.near
    poly(n, [(2.1 * math.cos(a), 13.05, 2.1 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 13)[:-1]], HO, UP)
    poly(n, [(-r, 6.0, -r), (r, 6.0, -r), (r, 6.0, r), (-r, 6.0, r)], SS, UP)
    # The dressed rings of the casting arches, and the iron binders through the walls.
    for out in ((0, 0, 1), (0, 0, -1), (1, 0, 0), (-1, 0, 0)):
        a, spring, half = V(out), 2.6 if out[2] else 2.4, 2.0 if out[2] else 1.8
        u, v, w = K.frame_of(out)
        for i in range(11):
            t = math.pi * (i + 0.5) / 11
            c = a * r + u * (half + 0.3) * math.cos(t) + V((0, spring + (half + 0.3) * math.sin(t), 0))
            stone = Mesh()
            box(stone, -0.3, 0.3, -0.27, 0.27, -0.05, 0.12, DR, bottom=True)
            put(n, stone, np.column_stack((u, v, w)) @ rot(rz=math.degrees(t)), c)
        for y in (8.0, 10.6):
            half_at = 5.35 + (4.0 - 5.35) * (y - 5.95) / 7.05
            obox(n, a * half_at + UP * y, out, -half_at - 0.15, half_at + 0.15, -0.12, 0.12, -0.05, 0.1, RD)
        fringe(n, rng, *(((-r, r), (r, r)) if out[2] > 0 else ((r, -r), (-r, -r)) if out[2] < 0 else ((r, r), (r, -r)) if out[0] > 0 else ((-r, -r), (-r, r))), (out[0], out[2]), 5.98, None, (0.4, 1.6), 0.5)
    fringe(n, rng, (-4, 4), (4, 4), (0, 1), 12.95, None, (0.4, 1.8), 0.7)
    fringe(n, rng, (4, 4), (4, -4), (1, 0), 12.95, None, (0.4, 1.8), 0.7)
    fringe(n, rng, (-4, -4), (-4, 4), (-1, 0), 12.95, None, (0.4, 1.8), 0.4)
    growth(n, rng, (-3.9, 3.9, -3.9, 3.9), 13.04, 5, (0.7, 1.5))
    blocks(n, rng, SS, (3.5, 9.5, 4.5, 9.5), 14, (0.6, 1.5), tilt=26)
    growth(n, rng, (-7.5, 9.5, -7.5, 9.5), 0.06, 12, (0.9, 2.2), SO)
    heaps(n, rng, BR, (-3, 3, 6, 7.5), 3, (0.9, 1.6), (0.3, 0.7))
    md.cols += [col_box(-r, r, -FOOT, 6.0, -r, r), K.moved(K.col_frustum(5.35, 4.0, 6.0, 13.0)), col_cyl(0, 0, 2.6, 13.0, 15.6, 8)]
    low_ruin(md, "iron_stack", r, r, 2.0, STACK, BR, 3.2, SS)
    rw = seeded("iron_stack_fall")
    A.heap(md.wreck, SS, 0, 0, 5.4, 3.8, rw, n=12, y=0.1)
    A.heap(md.wreck_far, SS, 0, 0, 5.4, 3.8, rw, n=7, y=0.1)
    return md


CHIMNEY_H = 33.0


def chimney_body(m, rng, far=False):
    n = 7 if far else 14
    box_walls(m, 2.5, 2.5, 0.8, ([(0, 5.6), (5.0, 5.6)], [(0, 5.6), (3.4, 5.6)]) * 2, BRICK, ([arch(1.7, 3.3, 0.0, 2.0, 0.8, 4 if far else 8)], (), (), ()), None)
    box(m, -2.7, 2.7, 5.6, 6.1, -2.7, 2.7, DR, bottom=True)
    levels = [(2.05, 6.1), (1.9, 11.0), (1.72, 17.0), (1.54, 23.0), (1.38, 29.0), (1.55, 30.2), (1.55, 31.4), (1.35, CHIMNEY_H)]
    tops = [33.0, 33.0, 32.2, 30.6, 29.2, 27.6, 28.4, 30.4, 31.6, 32.6, 33.0, 33.0, 33.0, 33.0]
    shell(m, 0, 0, levels, n, (lambda i, j: SB if j > 4 else OB, SB, DB), tops[::2 if far else 1], t=0.35)
    if far:
        return
    poly(m, [(1.5 * math.cos(a), 6.2, 1.5 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 13)[:-1]], HO, UP)
    for y in np.arange(8.5, 28.0, 3.2):
        r = float(np.interp(y, [b for _, b in levels], [a for a, _ in levels]))
        cylinder(m, 0, 0, r + 0.05, y, y + 0.22, n, RD)
    for y in np.arange(7.0, 27.0, 0.9):
        r = float(np.interp(y, [b for _, b in levels], [a for a, _ in levels]))
        beam(m, (r - 0.1, y, -0.22), (r + 0.2, y, 0.22), RD, 0.06)


def iron_chimney():
    """The works' brick chimney, 33 m, its crown broken on one side. Its wreck lies along +X, the way it falls."""
    rng = seeded("iron_chimney")
    md = Model()
    chimney_body(md.near, rng)
    chimney_body(md.far, rng, True)
    n = md.near
    heaps(n, rng, BR, (-4.5, 4.5, -4.5, -2.8), 3, (1.0, 1.8), (0.4, 0.9))
    blocks(n, rng, OB, (-5, 4, 2.8, 5.5), 8, (0.4, 1.1), tilt=26)
    fringe(n, rng, (-2.7, 2.7), (2.7, 2.7), (0, 1), 6.05, None, (0.4, 1.6), 0.7)
    growth(n, rng, (-5, 5, -5, 5), 0.06, 6, (0.7, 1.6), SO)
    md.cols += [col_box(-2.6, 2.6, -FOOT, 6.1, -2.6, 2.6), col_cyl(0, 0, 1.75, 6.1, CHIMNEY_H - 2, 8)]
    rw = seeded("iron_chimney_wreck")
    for m, far in ((md.wreck, False), (md.wreck_far, True)):
        box_walls(m, 2.5, 2.5, 0.8, [worn_top(rw, w, 4.4, 1.6, 1.4) for w in (5.0, 3.4, 5.0, 3.4)], BRICK, ((),) * 4, None)
        x = 3.6
        for size, r in ((5.0, 1.9), (4.0, 1.75), (4.6, 1.6), (3.4, 1.5)):
            part = Mesh()
            shell(part, 0, 0, [(r, 0.0), (r - 0.1, size)], 6 if far else 12, (OB, SB, DB), None, lambda i, j: i in ((2, 3) if far else (4, 5, 6)), t=0.35)
            put(m, A.lay(part, rot(rz=-90, ry=rw.uniform(-6, 6)), sink=0.35), None, (x, 0.0, rw.uniform(-0.8, 0.8)))
            x += size + rw.uniform(0.8, 1.8)
        heaps(m, rw, BR, (3, 27, -1.8, 1.8), 4 if far else 12, (1.4, 2.6), (0.5, 1.2))
    blocks(md.wreck, rw, OB, (2, 29, -4.5, 4.5), 26, (0.4, 1.4), tilt=30)
    md.debris += stones(rw, (4, 24, -2, 2), OB, 9, (0.6, 1.5))
    md.wreck_cols += [col_box(-2.5, 2.5, 0.0, 2.6, -2.5, 2.5), col_box(2.5, 25.0, 0.0, 2.4, -1.9, 1.9)]
    return md


HALL_X, HALL_Z, HALL_EAVE, HALL_RIDGE = 20.0, 7.6, 8.4, 13.0


def hall_truss(m, x, k=RD, t=0.2, share=1.0):
    """One iron roof truss across the hall at x."""
    z = HALL_Z - 0.4
    for s in (-1, 1):
        a, b = V((x, HALL_EAVE, s * z)), V((x, HALL_RIDGE, 0.0))
        if s > 0 and share < 1.0:
            beam(m, b, b + (a - b) * share, k, t)
            continue
        beam(m, a, b, k, t)
        beam(m, V((x, HALL_EAVE, s * z * 0.5)), a + (b - a) * 0.5, k, t * 0.7)
        beam(m, V((x, HALL_EAVE, s * z * 0.5)), b, k, t * 0.6)
    beam(m, (x, HALL_EAVE, -z), (x, HALL_EAVE, z if share == 1.0 else 0.0), k, t * 0.8)


def iron_hall():
    """The foundry: a brick hall 40 m long with tall arched windows and a round one in each gable. Its roof is down to a few
    iron trusses with some sheets on them, and its front has fallen out at one end."""
    rng = seeded("iron_hall")
    md = Model()
    hx, hz, t = HALL_X, HALL_Z, 0.7
    bays = [2.0 + 4.6 * i for i in range(8)]
    gable = [(0, HALL_EAVE), (0.4, HALL_EAVE + 0.5), (hz - t, HALL_RIDGE + 0.5), (2 * (hz - t) - 0.4, HALL_EAVE + 0.5), (2 * (hz - t), HALL_EAVE)]
    broken = [(0, HALL_EAVE), (0.4, HALL_EAVE + 0.5), (5.0, 11.6), (5.6, 10.0), (8.0, 9.2), (9.4, 7.0), (11.8, 6.4), (2 * (hz - t), 7.6)]
    c = hz - t
    rose = (9.0 - 1.1, [(c - 1.1 * math.cos(a), 9.0 + 1.1 * math.sin(a)) for a in np.linspace(0, math.pi, 9)])
    front = [(0, HALL_EAVE), (24.4, HALL_EAVE), (24.8, 7.0), (26.6, 6.2), (27.4, 3.2), (30.0, 1.6), (33.0, 1.0), (35.2, 2.4), (36.6, 5.4), (40, 7.4)]
    back = [(0, HALL_EAVE), (14, HALL_EAVE), (14.4, 7.4), (18, 6.8), (20, 7.8), (40, HALL_EAVE)]
    for m, k in ((md.near, 8), (md.far, 3)):
        lights = lambda skip=(): [arch(s, s + 2.2, 1.6, 5.4, 1.1, k) for i, s in enumerate(bays) if i not in skip]
        door = arch(c - 1.8, c + 1.8, -0.02, 3.4, 1.8, k)
        box_walls(m, hx, hz, t, (front, gable, back, broken), BRICK, (lights((3, 6)) + [arch(15.4, 18.8, -0.02, 3.8, 1.7, k)], [rose, door], lights(), [door]), None)
        for x, share in ((-15.6, 1.0), (-11.0, 1.0), (-6.4, 1.0), (-1.8, 0.5), (12.0, 0.35)):
            hall_truss(m, x, t=0.2 if m is md.near else 0.3, share=share)
        # The sheets left on the roof.
        slope = lambda x, f, s, lift=0.16: V((x, HALL_RIDGE - (HALL_RIDGE - HALL_EAVE) * f + lift, s * (hz - 0.4) * f))
        for x0, x1, f0, f1, s in ((-19.6, -11.0, 0.0, 0.55, -1), (-19.6, -14.0, 0.55, 1.0, -1), (-15.6, -6.4, 0.0, 0.4, 1), (-11.2, -6.6, 0.5, 0.9, 1), (12.0, 19.6, 0.1, 0.7, -1)):
            for lift, o in ((0.16, UP), (0.1, -UP)):
                poly(m, [slope(x0, f0, s, lift), slope(x1, f0, s, lift), slope(x1 - 0.6, f1, s, lift), slope(x0, f1, s, lift)], RT, o)
    n = md.near
    for f, s, x0, x1 in ((0.05, -1, -19.4, -6.4), (0.5, -1, -19.4, -1.8), (0.95, -1, -19.4, -6.4), (0.05, 1, -15.6, -1.8), (0.5, 1, -15.6, -6.4), (0.9, 1, -11.0, -6.4)):
        beam(n, slope(x0, f, s, 0.02), slope(x1, f, s, 0.02), RD, 0.14)
    for s in (-1, 1):
        # The crane's rail on its brackets, half of it down.
        beam(n, (-19.2, 6.4, s * 6.6), (4.0 if s < 0 else -2.0, 6.4, s * 6.6), RD, 0.3)
        for i in range(9):
            x = -hx + 0.65 + 4.67 * i
            if s < 0 or x < 5 or x > 15:
                obox(n, (x, 3.4, s * hz), (0, 0, s), -0.35, 0.35, -4.9, 4.4, 0.0, 0.28, OB)
        obox(n, (-7.7 if s > 0 else 0.0, 7.7, s * hz), (0, 0, s), -12.2 if s > 0 else -hx, 12.2 if s > 0 else hx - 15.0, -0.14, 0.14, 0.0, 0.2, DR)
    beam(n, (-9.0, 6.6, -6.6), (-9.0, 6.6, 6.6), RD, 0.5)
    down = Mesh()
    hall_truss(down, 0.0)
    put(n, A.lay(K.moved(down, None, (0, -HALL_EAVE, 0)), rot(0, 24, 78)), None, (5.5, 0.0, 0.5))
    put(n, A.lay(K.moved(down, None, (0, -HALL_EAVE, 0)), rot(0, -12, 86)), None, (15.0, 0.0, -1.0))
    ground(n, AH, -hx + 0.8, hx - 0.8, -hz + 0.8, hz - 0.8)
    heaps(n, rng, BR, (6, 17, 4, 9.5), 11, (1.2, 2.6), (0.5, 1.5))
    heaps(n, rng, SL, (-17, 17, -5.5, 5), 10, (1.2, 2.6), (0.4, 1.0))
    blocks(n, rng, OB, (5, 18, 6.5, 12), 14, (0.5, 1.3), tilt=28)
    timbers(n, rng, RD, (-16, 16, -5, 5), 10, (2.5, 6.0), 0.18, 20.0, 1.0)
    cylinder(n, -13.0, 2.4, 1.5, 0.0, 4.6, 12, RP, inner=SB)
    pipe(n, (-13.0, 4.2, 2.4), (-9.5, 5.6, 4.4), 0.45, RP)
    growth(n, rng, (-18, 18, -6.5, 6.5), 0.1, 22, (0.8, 2.2), SO)
    fringe(n, rng, (-20, hz), (4, hz), (0, 1), HALL_EAVE - 0.05, None, (0.5, 2.8), 0.35)
    fringe(n, rng, (20, -hz), (-20, -hz), (0, -1), HALL_EAVE - 0.4, None, (0.5, 2.8), 0.4)
    md.cols += [wall_col((-hx, hz), (4.5, hz), t, HALL_EAVE), wall_col((4.5, hz), (16.0, hz), t, 2.4), wall_col((16.0, hz), (hx, hz), t, 6.0), wall_col((hx, -hz), (-hx, -hz), t, 7.6),
                col_box(hx - t, hx, -FOOT, 9.6, -hz, hz), col_box(-hx, -hx + t, -FOOT, 8.6, -hz, hz)]
    low_ruin(md, "iron_hall", hx, hz, t, BRICK, BR, 2.4, OB, RD, 12)
    for x, y in ((-12.0, 30), (-3.0, -20), (8.0, 12)):
        put(md.wreck, A.lay(K.moved(down, None, (0, -HALL_EAVE, 0)), rot(0, y, 80)), None, (x, 0.0, 0.0))
    heaps(md.wreck, seeded("iron_hall_tin"), RT, (-16, 16, -5, 5), 8, (1.6, 3.0), (0.4, 0.9))
    return md


def iron_ovens():
    """A bay of the coke ovens, 16 m: four beehives in a bank behind a stone front, their charging holes along the top under
    grass."""
    rng = seeded("iron_ovens")
    md = Model()
    h, z, top = BAY / 2, 3.0, 3.6
    line = [(0, top), (7.0, top), (7.3, 3.0), (9.4, 2.9), (9.8, top), (16, top)]
    for m in (md.near, md.far):
        far = m is md.far
        wall(m, (-h, z), (h, z), 0.9, line, STACK, [arch(c - 1.0, c + 1.0, 0.5, 1.5, 1.0, 5 if far else 8) for c in (2.0, 6.0, 10.0, 14.0)], None, foot=-FOOT)
        poly(m, [(-h, 0.0, z - 1.7), (h, 0.0, z - 1.7), (h, 3.0, z - 1.7), (-h, 3.0, z - 1.7)], HO, (0, 0, 1))
        poly(m, [(-h, 0.5, z - 0.4), (h, 0.5, z - 0.4), (h, 0.5, z - 1.7), (-h, 0.5, z - 1.7)], AH, UP)
        poly(m, [(-h, top - 0.35, z - 0.3), (h, top - 0.35, z - 0.3), (h, top + 0.1, -2.6), (-h, top + 0.1, -2.6)], SO, UP)
        poly(m, [(-h, top + 0.1, -2.6), (h, top + 0.1, -2.6), (h, -0.4, -8.0), (-h, -0.4, -8.0)], SO, (0, 1, -1))
        for x, s in ((-h, -1), (h, 1)):
            poly(m, [(x, -0.4, z - 0.4), (x, top - 0.35, z - 0.4), (x, top + 0.1, -2.6), (x, -0.4, -8.0)], SO, (s, 0, 0))
        # The bench the coke was drawn onto.
        box(m, -h, h, -0.4, 0.45, z + 0.45, z + 3.4, SS)
    n = md.near
    for c in (-6.0, -2.0, 2.0, 6.0):
        cylinder(n, c, -0.6, 0.75, top - 0.4, top + 0.42, 10, OB, inner=SB)
        poly(n, [(c + 0.7 * math.cos(a), top + 0.16, -0.6 + 0.7 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 11)[:-1]], HO, UP)
        for i in range(7):
            t = math.pi * (i + 0.5) / 7
            stone = Mesh()
            box(stone, -0.22, 0.22, -0.24, 0.24, -0.05, 0.1, OB, bottom=True)
            put(n, stone, rot(rz=math.degrees(t)), (c + 1.2 * math.cos(t), 1.5 + 1.2 * math.sin(t), z + 0.45))
        soot(n, rng, (c, 2.75, z + 0.45), (0, 0, 1), 1.5, 0.8, SK)
        if rng.uniform() < 0.6:
            A.heap(n, SL, c + rng.uniform(-0.6, 0.6), z + 1.6, 1.3, 1.1, rng, n=9, y=0.42)
    blocks(n, rng, SS, (-1.5, 2.5, z + 0.8, z + 4.5), 7, (0.4, 1.1), y=0.3, tilt=26)
    fringe(n, rng, (-h, z + 0.45), (h, z + 0.45), (0, 1), top - 0.1, None, (0.3, 1.5), 0.4)
    growth(n, rng, (-h, h, z + 0.5, z + 3.3), 0.49, 7, (0.6, 1.4), SO)
    md.cols += [col_box(-h, h, -FOOT, top, -2.6, z + 0.45), K.moved(col_box(-h, h, -0.4, 0.45, z + 0.45, z + 3.4))]
    rw = seeded("iron_ovens_wreck")
    for m in (md.wreck, md.wreck_far):
        wall(m, (-h, z), (h, z), 0.9, worn_top(rw, BAY, 2.2, 0.4, 2.0), STACK, (), None, foot=-FOOT)
        poly(m, [(-h, 1.0, z - 0.4), (h, 1.0, z - 0.4), (h, 1.6, -3.0), (-h, 1.6, -3.0)], BR, UP)
        poly(m, [(-h, 1.6, -3.0), (h, 1.6, -3.0), (h, -0.4, -8.0), (-h, -0.4, -8.0)], SO, (0, 1, -1))
        box(m, -h, h, -0.4, 0.45, z + 0.45, z + 3.4, SS)
    heaps(md.wreck, rw, BR, (-7, 7, -2.5, z + 1.5), 11, (1.2, 2.4), (1.2, 2.2))
    blocks(md.wreck, rw, SS, (-7, 7, z, z + 5.5), 14, (0.5, 1.3), y=0.3, tilt=28)
    md.debris += stones(rw, (-7, 7, 0, z + 2), SS, 7)
    md.wreck_cols.append(col_box(-h, h, -0.4, 1.4, -4.0, z + 0.5))
    return md


def iron_stoves():
    """The furnace's three hot blast stoves, tall rusted cylinders under domes, one burst open on its brick, with the blast
    main along their feet."""
    rng = seeded("iron_stoves")
    md = Model()
    r, H = 2.7, 16.5
    levels = [(r, y) for y in (0.0, 4.0, 8.0, 12.0, H)]
    cap = [(r * math.cos(b), H + 2.2 * math.sin(b)) for b in np.linspace(0, math.pi / 2, 5)]
    cap[-1] = (0.12, cap[-1][1])
    for m, n in ((md.near, 14), (md.far, 7)):
        far = n == 7
        for x, lost, open_ in ((-7.0, lambda i, j: False, False), (0.0, lambda i, j: False, False), (7.0, (lambda i, j: (i == 1 and j > 1)) if far else (lambda i, j: (i in (2, 3, 4) and j == 3) or (i in (3, 4) and j == 2) or (i == 3 and j == 1)), True)):
            box(m, x - 3.2, x + 3.2, -0.6, 0.5, -3.2, 3.2, DB)
            shell(m, x, 0, levels, n, (RP, SB if open_ else None, RD), None, lost, t=0.35)
            shell(m, x, 0, cap, n, (RD, SB if open_ else None, RD), None, (lambda i, j: open_ and i in ((0, 1, 2) if far else (1, 2, 3, 4, 5, 6))), t=0.1)
            for y in (4.0, 8.0, 12.0, H):
                cylinder(m, x, 0, r + 0.08, y - 0.12, y + 0.12, n, RD)
        pipe(m, (-11.0, 3.2, 4.4), (4.6, 3.2, 4.4), 0.75, RP, 5 if far else 10)
        pipe(m, (5.6, 1.4, 4.8), (12.0, 0.7, 6.4), 0.75, RP, 5 if far else 10)
    n = md.near
    cylinder(n, 7.0, 0, 1.7, 0.5, 12.6, 10, OB, tops=[11.0, 12.6, 12.0, 9.4, 8.0, 9.0, 11.4, 12.6, 12.2, 11.6], inner=SB)
    for x in (-7.0, 0.0, 7.0):
        if x < 6:
            pipe(n, (x, 3.2, 4.4), (x, 3.2, 2.4), 0.45, RD)
            cylinder(n, x, 4.4, 0.5, 3.2, 4.6, 8, RD, top=RD)
        beam(n, (x - 3.0, -0.2, 4.4), (x - 3.0, 2.6, 4.4), RD, 0.24)
    # A broken walkway over the domes.
    for x0, x1, dy in ((-7.0, 0.0, 0.0), (0.0, 4.6, -1.5)):
        poly(n, [(x0, 18.9, -0.5), (x1, 18.9 + dy, -0.5), (x1, 18.9 + dy, 0.5), (x0, 18.9, 0.5)], RD, UP)
        poly(n, [(x0, 18.85, -0.5), (x1, 18.85 + dy, -0.5), (x1, 18.85 + dy, 0.5), (x0, 18.85, 0.5)], RD, -UP)
        for z in (-0.5, 0.5):
            beam(n, (x0, 19.9, z), (x1, 19.9 + dy, z), RD, 0.07)
            for f in np.linspace(0, 1, 5):
                beam(n, (x0 + (x1 - x0) * f, 18.9 + dy * f, z), (x0 + (x1 - x0) * f, 19.9 + dy * f, z), RD, 0.07)
    heaps(n, rng, BR, (5, 10, 3.2, 6.5), 6, (1.0, 2.0), (0.5, 1.2))
    blocks(n, rng, OB, (4, 11, 3, 8), 10, (0.4, 1.1), tilt=28)
    growth(n, rng, (-11, 11, 3.4, 7.0), 0.07, 9, (0.8, 1.7), SO)
    fringe(n, rng, (-10.0, 3.2), (3.0, 3.2), (0, 1), 0.5, None, (0.2, 0.6), 0.6)
    md.cols += [col_cyl(x, 0, r, -0.6, H + 1.6, 8) for x in (-7.0, 0.0, 7.0)] + [col_box(-11.0, 4.6, 2.4, 4.0, 3.7, 5.1)]
    rw = seeded("iron_stoves_wreck")
    for m, n_ in ((md.wreck, 14), (md.wreck_far, 7)):
        for x, hi in ((-7.0, 5.0), (0.0, 3.2), (7.0, 4.4)):
            box(m, x - 3.2, x + 3.2, -0.6, 0.5, -3.2, 3.2, DB)
            shell(m, x, 0, [(r, 0.4), (r, 5.0)], n_, (RP, SB, RD), jagged(rw, n_, 1.2, hi), t=0.35)
            A.heap(m, BR, x, 0.0, 2.3, hi * 0.7, rw, n=9, y=0.4)
        for x, z, y in ((-4.0, 6.0, 20), (6.0, -7.0, -15)):
            part = Mesh()
            shell(part, 0, 0, [(r, 0.0), (r, 9.0)], n_, (RP, SB, RD), None, lambda i, j: i % 6 == 1, t=0.2)
            put(m, A.lay(part, rot(rz=-86, ry=y), sink=0.7), None, (x - 4.0, 0.0, z))
    blocks(md.wreck, rw, OB, (-11, 11, -6, 9), 22, (0.4, 1.3), tilt=28)
    heaps(md.wreck, rw, BR, (-10, 10, 2.5, 7), 7, (1.2, 2.4), (0.4, 1.1))
    md.debris += stones(rw, (-8, 8, -2, 3), RP, 5, (0.9, 1.9)) + stones(rw, (-8, 8, -2, 3), OB, 5, (0.5, 1.1))
    md.wreck_cols += [col_box(-10.0, 10.0, -0.6, 2.4, -3.2, 3.2)]
    return md


def iron_engine():
    """The blowing engine's house: brick walls round the great flywheel, which stands in its pit clear over the broken
    front."""
    rng = seeded("iron_engine")
    md = Model()
    tops = ([(0, 7.0), (2.6, 7.2), (3.0, 5.0), (5.0, 2.6), (8.6, 1.8), (10.4, 3.4), (11.4, 6.4), (13, 7.4)], [(0, 7.4), (8.8, 8.4)], [(0, 8.4), (13, 8.4)], [(0, 8.4), (5, 7.8), (6, 6.2), (8.8, 6.8)])
    for m in (md.near, md.far):
        lights = lambda *at: [arch(s, s + 1.4, 1.8, 4.6, 0.7, 8 if m is md.near else 3) for s in at]
        box_walls(m, 6.5, 5.0, 0.6, tops, BRICK, ([], lights(1.4, 5.8), lights(1.6, 5.8, 10.0), lights(1.4, 5.8)), None)
        far = m is md.far
        K.spoked(m, (-0.6, 2.9, 0.6), 3.7, RD, 12 if far else 24, 8, 0.4 if far else 0.34)
        box(m, 2.4, 4.6, 0.0, 1.2, -1.0, 2.2, SS)
        cylinder(m, 3.5, 0.6, 0.95, 1.2, 4.4, 6 if far else 12, RP, top=RD)
        box(m, -1.4, 0.2, 0.0, 2.4, 1.1, 1.9, SS)
        box(m, -1.4, 0.2, 0.0, 2.4, -0.7, 0.1, SS)
    n = md.near
    beam(n, (-0.6, 2.9, -0.9), (-0.6, 2.9, 2.1), RD, 0.4)
    beam(n, (-0.6, 2.9, 2.0), (3.5, 5.6, 1.4), RD, 0.3)
    beam(n, (3.5, 4.4, 0.6), (3.5, 5.8, 0.6), RD, 0.26)
    ground(n, AH, -5.8, 5.8, -4.3, 4.3)
    heaps(n, rng, BR, (-3, 4, 3.2, 6.5), 7, (1.0, 2.0), (0.5, 1.2))
    blocks(n, rng, OB, (-4, 5, 5, 9), 11, (0.4, 1.2), tilt=28)
    timbers(n, rng, GC, (-5, 5, -3.5, 3.5), 7, (2.5, 5.0), 0.22, 30.0, 1.4)
    for y in (0.35, 7.9):
        obox(n, (0, y, -5.0), (0, 0, -1), -6.55, 6.55, -0.14, 0.14, 0.0, 0.16, DR)
        obox(n, (6.5, y if y < 1 else 7.2, 0), (1, 0, 0), -5.0, 5.0, -0.14, 0.14, 0.0, 0.16, DR)
    fringe(n, rng, (6.5, -5.0), (-6.5, -5.0), (0, -1), 8.3, None, (0.5, 2.4), 0.5)
    fringe(n, rng, (-6.5, -4.4), (-6.5, 0.4), (-1, 0), 7.75, None, (0.5, 2.0), 0.7)
    growth(n, rng, (-6, 6, -4, 8), 0.1, 10, (0.7, 1.7), SO)
    md.cols += [col_box(-6.5, 6.5, -FOOT, 8.0, -5.0, -4.4), col_box(-6.5, -5.9, -FOOT, 7.0, -4.4, 5.0), col_box(5.9, 6.5, -FOOT, 7.6, -4.4, 5.0), col_box(-4.5, 4.6, 0.0, 5.0, -1.0, 2.2)]
    low_ruin(md, "iron_engine", 6.5, 5.0, 0.6, BRICK, BR, 1.8, OB, GC)
    for m in (md.wreck, md.wreck_far):
        part = Mesh()
        K.spoked(part, (0, 0, 0), 3.7, RD, 12 if m is md.wreck_far else 24, 8, 0.36)
        put(m, A.lay(part, rot(rx=62, ry=20)), None, (-0.8, 0.0, 1.0))
    return md


def iron_slag():
    """The slag heap: a dumped ridge with a flat crest, gullied, grass taking its foot."""
    md = Model()
    hx, hz, top = 24.0, 14.0, 8.5

    def height(x, z):
        ragged = 1.0 + 0.08 * math.sin(0.9 * x + 1.3) + 0.06 * math.sin(2.1 * x + 0.7 * z)
        e = max(abs(x) / (hx * ragged) - 0.42, 0.0) / 0.58, max(abs(z) / (hz * ragged) - 0.28, 0.0) / 0.72
        s = min(1.0, math.hypot(*e))
        return top * (1.0 - s) * (1.0 + 0.10 * math.sin(1.1 * x) * s) + 0.35 * math.sin(0.7 * x) * math.cos(0.8 * z) * (1 - s) - 0.4

    for m, nx, nz in ((md.near, 26, 16), (md.far, 10, 6)):
        xs, zs = np.linspace(-hx * 1.1, hx * 1.1, nx + 1), np.linspace(-hz * 1.12, hz * 1.12, nz + 1)
        for a, b in zip(xs, xs[1:]):
            for c, d in zip(zs, zs[1:]):
                pts = [V((x, height(x, z), z)) for x, z in ((a, c), (b, c), (b, d), (a, d))]
                if max(p[1] for p in pts) < -0.38:
                    continue
                y = np.mean([p[1] for p in pts])
                grown = y < 1.5 + 1.3 * math.sin(0.21 * a + 0.13 * c)
                k = SO if grown else SL
                poly(m, pts[:3], k, UP)
                poly(m, [pts[0], pts[2], pts[3]], k, UP)
    rng = seeded("iron_slag")
    blocks(md.near, rng, SL, (-20, 20, 10, 15.5), 14, (0.8, 2.0), tilt=30)
    md.cols.append(K.moved(col_box(-hx * 0.45, hx * 0.45, -0.4, top - 0.6, -hz * 0.3, hz * 0.3)))
    side = Mesh()
    S.frustum_rect(side, hx * 0.92, hz * 0.9, hx * 0.5, hz * 0.36, -0.4, top - 1.2, 0, top=0)
    poly(side, [(-hx * 0.92, -0.4, -hz * 0.9), (hx * 0.92, -0.4, -hz * 0.9), (hx * 0.92, -0.4, hz * 0.9), (-hx * 0.92, -0.4, hz * 0.9)], 0, -UP)
    md.cols[0] = side
    return md


S.LANDMARKS = [("burnt_street", burnt_street, "Burnt town street, 16 m bay", "derelict"), ("iron_slag", iron_slag, "Slag heap, 50 m", "derelict")]
S.KIT_ATLAS = {"derelict": 1024}
S.LIT = ()
S.WORKS = [
    ("burnt_elevator", burnt_elevator, "Gutted elevator, 38 m", 2048, 1024),
    ("burnt_crib", burnt_crib, "Burnt timber elevator", 1024, 512),
    ("burnt_store", burnt_store, "Burnt stores, 16 m bay", 1024, 512),
    ("burnt_bank", burnt_bank, "Burnt bank", 1024, 512),
    ("burnt_house", burnt_house, "Burnt house", 512, 256),
    ("burnt_church", burnt_church, "Burnt church", 1024, 512),
    ("burnt_tank", burnt_tank, "Rusted water tower", 512, 256),
    ("iron_furnace", iron_furnace, "Blast furnace, 29 m", 2048, 1024),
    ("iron_stack", iron_stack, "Stone furnace stack", 1024, 512),
    ("iron_chimney", iron_chimney, "Works chimney, 33 m", 1024, 512),
    ("iron_hall", iron_hall, "Foundry, 40 m", 2048, 1024),
    ("iron_ovens", iron_ovens, "Coke ovens, 16 m bay", 1024, 512),
    ("iron_stoves", iron_stoves, "Hot blast stoves", 1024, 512),
    ("iron_engine", iron_engine, "Blowing engine house", 1024, 512),
]

if __name__ == "__main__":
    S.main()
