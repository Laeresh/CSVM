"""The generated worlds' landmark ruins, old and roofless: a desert's adobe mission (a church with a broken bell tower and
a fallen dome, the arcade and cells of its quadrangle, a corral wall, a well and a cross) and an island's stone temple (a
stepped pyramid with a shrine on it, a corbelled gate, idols, side shrines, a wall and a paved way).

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species ruins, its lines starting
SETPIECES: the bake, the export and the render cells are setpieces.py's, on this module's tables. The pyramid and the
paved way stand and never die. Every other model is a destructible with a wreck and a far stand-in.

Frames, metres, Y up, each model's front toward +Z. The church's origin is under its nave, the others' under their middle.
A bay runs along X, BAY long.
"""

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import setpieces as S  # noqa: E402
import coal_town as A  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import (V, Mesh, Model, beam, box, col_box, col_cyl, cylinder, face_on, moved, obox, poly, put,  # noqa: E402
                       rot, slab)

UP = K.UP
S.MATS += [
    # The mission: bare sun-dried brick, the limewash still on it, the same wash indoors and in shade, fallen earth.
    ("adobe", "clay_block_wall", 2.0, (1.30, 1.16, 1.00), None, 0.0),
    ("adobe_wash", "clay_plaster", 2.0, (1.0, 1.0, 1.0), (0.83, 0.76, 0.62), 0.82),
    ("adobe_dim", "clay_plaster", 2.0, (1.0, 1.0, 1.0), (0.66, 0.55, 0.41), 0.60),
    ("adobe_melt", "clay_plaster", 2.0, (1.0, 1.0, 1.0), (0.62, 0.49, 0.34), 0.45),
    ("dressed_tan", "stone_block_wall", 2.1, (1.0, 1.0, 1.0), (0.70, 0.60, 0.46), 0.70),
    ("roof_tile", "clay_roof_tiles_02", 2.5, (0.92, 0.86, 0.80), None, 0.0),
    ("viga", "weathered_planks", 2.0, (0.80, 0.70, 0.60), None, 0.0),
    ("bronze", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.24, 0.30, 0.24), 0.85),
    # The temple: the photo's courses at twice their size, so a block is a metre high.
    ("temple_stone", "mossy_sandstone", 3.8, (1.0, 1.0, 1.0), (0.54, 0.54, 0.46), 0.62),
    ("temple_pale", "mossy_sandstone", 3.8, (1.0, 1.0, 1.0), (0.63, 0.63, 0.55), 0.62),
    ("temple_dark", "mossy_sandstone", 3.8, (1.0, 1.0, 1.0), (0.38, 0.40, 0.32), 0.62),
    ("temple_rubble", "gravel_stones", 5.0, (1.0, 1.0, 1.0), (0.50, 0.48, 0.38), 0.75),
    ("temple_paving", "mossy_cobblestone", 5.0, (0.95, 0.96, 0.90), None, 0.0),
    ("temple_moss", "concrete_moss", 3.0, (0.95, 1.0, 0.80), None, 0.0),
    ("creeper", "forest_leaves_03", 2.3, (0.80, 1.20, 0.50), None, 0.0),
    ("temple_sod", "withered_grass", 2.0, (1.0, 1.0, 1.0), (0.34, 0.42, 0.17), 0.8),
    ("hollow", None, 1.0, (0.05, 0.047, 0.04), None, 0.0),
]
S.M.clear()
S.M.update({name: i for i, (name, *_) in enumerate(S.MATS)})
M = S.M
AD, AW, AI, AM, DT = M["adobe"], M["adobe_wash"], M["adobe_dim"], M["adobe_melt"], M["dressed_tan"]
RT, VG, BZ, HO, ST = M["roof_tile"], M["viga"], M["bronze"], M["hollow"], M["steel"]
TS, TP, TD, PV, MO, CR = M["temple_stone"], M["temple_pale"], M["temple_dark"], M["temple_paving"], M["temple_moss"], M["creeper"]
RB, SO = M["temple_rubble"], M["temple_sod"]
K.configure([t for _, _, t, *_ in S.MATS], M["char"])
S.STAINED += ("adobe_wash", "temple_stone", "temple_pale")
seeded = S.seeded

# ---- the kit's numbers (SetPieceKit.cs holds the bay)

BAY, FOOT = 16.0, 1.5


# ---- walls with worn tops and openings

def arch(s0, s1, sill, spring, rise, n=8):
    """An opening from s0 to s1 along a wall, its sill at sill and its head a round arch over spring."""
    c, a = (s0 + s1) / 2, (s1 - s0) / 2
    return sill, [(c - a * math.cos(t), spring + rise * math.sin(t)) for t in np.linspace(0, math.pi, n + 1)]


def lintel(s0, s1, sill, head):
    """A square-headed opening."""
    return sill, [(s0, head), (s1, head)]


def corbel(s0, s1, sill, spring, rise, steps=6):
    """An opening whose head steps in to its middle, each course overhanging the one below."""
    c, a, head = (s0 + s1) / 2, (s1 - s0) / 2, []
    for i in range(steps):
        x, y = a * (1 - i / steps), spring + rise * (i + 1) / steps
        head += [(c - x + (0.0 if i == 0 else 0.004), y), (c - a * (1 - (i + 1) / steps) - (0.002 if i == steps - 1 else 0.0), y)]
    return sill, head + [(2 * c - s, y) for s, y in reversed(head)]


def worn_top(rng, length, high, low, step=2.2, ends=(None, None)):
    """A worn wall's top as (s, height): a wandering line between low and high that breaks down in steps here and there."""
    out, s, h = [], 0.0, ends[0] or rng.uniform(low, high)
    while s < length:
        out.append((s, h))
        s += step * rng.uniform(0.6, 1.4)
        new = float(np.clip(h + rng.uniform(-0.45, 0.45) * (high - low), low, high))
        if s < length and rng.uniform() < 0.3:
            out.append((s - 0.02, h))
        h = new
    out.append((length, ends[1] or h))
    return out


def wall(m, p, q, t, tops, skin, holes=(), rng=None, foot=0.0, cap=0.16, lean=0.0, step=3.0, ends=(True, True)):
    """A wall whose middle line runs from p to q, (x, z) each, t thick, its outside to the left of the way seen from above
    with Z down the page, so along +X it faces +Z. tops is its top line over the way and holes its openings (arch, lintel,
    corbel). skin is (outside, inside, bare): with rng the bare brick shows in a ragged band under the top, on stone a third as
    deep. The top is rounded by cap, and the faces lean in by lean a metre of height."""
    p, q = V((p[0], 0.0, p[1])), V((q[0], 0.0, q[1]))
    length = float(np.linalg.norm(q - p))
    d = (q - p) / length
    n = V((-d[2], 0.0, d[0]))
    ts, th = [a for a, _ in tops], [b for _, b in tops]
    top = lambda s: float(np.interp(s, ts, th))
    cuts = {0.0, length} | {min(max(a, 0.0), length) for a in ts} | set(np.arange(step, length - 0.5, step).tolist())
    for _, head in holes:
        cuts |= {s for s, _ in head}
        # No sampled cut inside an opening, or its reveal would be cut in two.
    cuts = sorted(cuts)
    cuts = [c for i, c in enumerate(cuts) if i == 0 or c - cuts[i - 1] > 1e-4]
    cuts[-1] = length
    outer, inner, bare = skin
    at = lambda s, y, side: p + d * s + UP * y + n * side * (t / 2 - lean * max(y - foot, 0.0))
    depth = 0.35 if bare == TP else 1.0
    band = lambda: 0.0 if rng is None else depth * float(rng.choice((0.25, 0.5, 0.9, 1.5, 2.4), p=(0.25, 0.3, 0.25, 0.14, 0.06)))
    drop = [band() for _ in cuts]

    def quad(a, b, ya, yb, za, zb):
        # Both faces of the wall between two cuts, from ya, yb up to za, zb.
        if za - ya < 1e-3 and zb - yb < 1e-3:
            return
        for side, k in ((1, outer), (-1, inner)):
            yield side, k, [at(a, ya, side), at(b, yb, side), at(b, zb, side), at(a, za, side)]

    def face(pts, k, out):
        pts = [x for i, x in enumerate(pts) if np.linalg.norm(x - pts[i - 1]) > 1e-4]
        if len(pts) > 2:
            poly(m, pts, k, out)

    for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
        mid, cur = (a + b) / 2, (foot, foot)
        ha, hb = top(a), top(b)
        for low, head in sorted(((lo, hd) for lo, hd in holes if hd[0][0] < mid < hd[-1][0]), key=lambda h: h[0]):
            u, v = [s for s, _ in head], [y for _, y in head]
            ya, yb = min(low, ha - cap), min(low, hb - cap)
            for side, k, pts in quad(a, b, cur[0], cur[1], ya, yb):
                face(pts, k, n * side)
            if low > foot:
                face([at(a, ya, 1), at(b, yb, 1), at(b, yb, -1), at(a, ya, -1)], bare, UP)
            cur = (float(np.interp(a, u, v)), float(np.interp(b, u, v)))
            if cur[0] < ha - cap or cur[1] < hb - cap:
                face([at(a, cur[0], 1), at(b, cur[1], 1), at(b, cur[1], -1), at(a, cur[0], -1)], inner, -UP)
        ta, tb = ha - cap, hb - cap
        if cur[0] >= ta - 1e-3 and cur[1] >= tb - 1e-3:
            continue
        ca, cb = min(cur[0], ta), min(cur[1], tb)
        ma, mb = max(ta - drop[i], ca), max(tb - drop[i + 1], cb)
        for side, k, pts in quad(a, b, ca, cb, ma, mb):
            face(pts, k, n * side)
        for side, _, pts in quad(a, b, ma, mb, ta, tb):
            face(pts, bare, n * side)
        # The rounded top: a chamfer either side of a narrow crest.
        inset = min(cap * 1.4, t * 0.3)
        crest = lambda s, y, side: at(s, y, side) - n * side * inset
        for side in (1, -1):
            face([at(a, ta, side), at(b, tb, side), crest(b, hb, side), crest(a, ha, side)], bare, n * side + UP)
        face([crest(a, ha, 1), crest(b, hb, 1), crest(b, hb, -1), crest(a, ha, -1)], bare, UP)
    for low, head in holes:
        for (s, y), o in ((head[0], d), (head[-1], -d)):
            y = min(y, top(s) - cap)
            if y > low + 0.05:
                face([at(s, low, 1), at(s, low, -1), at(s, y, -1), at(s, y, 1)], inner, o)
    for on, s, o in ((ends[0], 0.0, -d), (ends[1], length, d)):
        if on:
            face([at(s, foot, 1), at(s, foot, -1), at(s, top(s) - cap, -1), at(s, top(s), 0), at(s, top(s) - cap, 1)], bare, o)


def wall_col(p, q, t, h, foot=-FOOT):
    """A wall's collision box, h high."""
    d = V((q[0] - p[0], 0.0, q[1] - p[1]))
    length = float(np.linalg.norm(d))
    c = V(((p[0] + q[0]) / 2, 0.0, (p[1] + q[1]) / 2))
    return moved(col_box(-length / 2, length / 2, foot, h, -t / 2, t / 2), rot(ry=-math.degrees(math.atan2(d[2], d[0]))), c)


def drift(m, rng, p, q, out, k, high=0.9, wide=1.5, step=2.0):
    """The earth washed down off a wall, banked along its foot from p to q (x, z) on the side out."""
    p, q, out = V((p[0], 0.0, p[1])), V((q[0], 0.0, q[1])), V((out[0], 0.0, out[1]))
    length = float(np.linalg.norm(q - p))
    count = max(2, int(round(length / step)))
    line = []
    for i in range(count + 1):
        taper = 0.25 if i in (0, count) else 1.0
        at = p + (q - p) * i / count
        line.append((at - out * 0.1 + UP * high * taper * rng.uniform(0.35, 1.0), at + out * wide * (0.4 + 0.6 * taper) * rng.uniform(0.6, 1.2) - UP * 0.1))
    for (ha, fa), (hb, fb) in zip(line, line[1:]):
        poly(m, [ha, fa, fb], k, out + UP)
        poly(m, [ha, fb, hb], k, out + UP)


def heaps(m, rng, k, rect, count, r=(1.0, 2.2), h=(0.4, 1.0), y=0.0):
    x0, x1, z0, z1 = rect
    for _ in range(count):
        size = rng.uniform(*r)
        A.heap(m, k, rng.uniform(x0, x1), rng.uniform(z0, z1), size, y + rng.uniform(*h), rng, n=9, y=y - 0.05)


def blocks(m, rng, k, rect, count, size=(0.7, 1.5), y=0.0, tilt=16.0):
    """Fallen squared stones lying about a rectangle, half sunk."""
    x0, x1, z0, z1 = rect
    for _ in range(count):
        a, b, c = rng.uniform(*size), rng.uniform(*size) * 0.7, rng.uniform(*size) * 0.6
        stone = Mesh()
        box(stone, -a / 2, a / 2, 0.0, c, -b / 2, b / 2, k)
        put(m, stone, rot(rng.uniform(-tilt, tilt), rng.uniform(0, 360), rng.uniform(-tilt, tilt)), (rng.uniform(x0, x1), y - 0.3 * c, rng.uniform(z0, z1)))


def stones(rng, rect, k, count, size=(0.6, 1.3)):
    """The wreck's thrown pieces: squared lumps, each its own mesh."""
    out = []
    for _ in range(count):
        m = Mesh()
        blocks(m, rng, k, rect, 1, size)
        out.append(m)
    return out


# ---- the mission's church

NAVE, NAVE_T, FRONT, CROSS, BACK = 6.5, 1.3, 20.0, -13.0, -27.0
TOWER_X, TOWER_Z, TOWER_R = 9.4, 17.2, 2.8
CHURCH_SKIN = (AW, AI, AD)


def espadana(broken):
    """The church front's top line: a curved gable over the door, its right shoulder broken where the tower fell."""
    half = [(0.0, 10.2), (1.3, 10.4), (1.9, 11.4), (2.6, 11.9), (3.1, 12.2), (3.12, 13.2), (3.9, 13.9), (4.8, 14.9), (5.7, 15.5), (6.6, 15.7)]
    other = [(13.2 - s, h) for s, h in reversed(half[:-1])]
    if broken:
        other = [(7.5, 15.5), (8.4, 14.9), (8.9, 14.2), (9.3, 13.1), (9.32, 11.9), (10.4, 11.2), (11.2, 10.1), (12.2, 9.2), (13.2, 8.6)]
    return half + other


def ringed(m, cx, cz, r, t, tops, skin, holes, rng, foot, lean=0.0):
    """Four walls round a square tower r in half width. tops and holes are lists by side: front, right, back, left."""
    c = r - t / 2
    corners = [(-r, c), (r, c)], [(c, r - t), (c, -r + t)], [(r, -c), (-r, -c)], [(-c, -r + t), (-c, r - t)]
    for (p, q), top, hole in zip(corners, tops, holes):
        wall(m, (cx + p[0], cz + p[1]), (cx + q[0], cz + q[1]), t, top, skin, hole, rng, foot=foot, lean=lean)


def dome(m, cx, cz, y, r, gone, squash=0.85, n=16, rings=5, t=0.35, skin=(AW, AI, AD)):
    """A dome's shell with the cells gone(i, j) names missing, its broken edge showing the brick."""
    def at(i, j, rr):
        a, b = 2 * math.pi * i / n, 0.5 * math.pi * j / rings
        return V((cx + rr * math.cos(b) * math.cos(a), y + rr * squash * math.sin(b), cz + rr * math.cos(b) * math.sin(a)))
    there = lambda i, j: 0 <= j < rings and not gone(i % n, j)
    for i in range(n):
        for j in range(rings):
            if not there(i, j):
                continue
            mid = at(i + 0.5, j + 0.5, 1.0) - V((cx, y, cz))
            for rr, k, s in ((r, skin[0], 1), (r - t, skin[1], -1)):
                pts = [at(i, j, rr), at(i + 1, j, rr), at(i + 1, j + 1, rr), at(i, j + 1, rr)]
                poly(m, pts[:3] if j == rings - 1 else pts, k, mid * s)
            for (i2, j2), (a, b) in (((i - 1, j), ((i, j), (i, j + 1))), ((i + 1, j), ((i + 1, j), (i + 1, j + 1))), ((i, j + 1), ((i, j + 1), (i + 1, j + 1)))):
                if j2 < rings and not there(i2, j2) and not (j == rings - 1 and i2 == i):
                    pts = [at(*a, r), at(*b, r), at(*b, r - t), at(*a, r - t)]
                    poly(m, pts, skin[2], at(i2 + 0.5, j2 + 0.5, r) - at(i + 0.5, j + 0.5, r))


def bell(m, x, y, z, r=0.55):
    """A bronze bell hung from y."""
    for (r0, y0), (r1, y1) in zip(((r, -1.15), (r * 0.72, -0.85), (r * 0.6, -0.35)), ((r * 0.72, -0.85), (r * 0.6, -0.35), (r * 0.25, 0.0))):
        A.frustum(m, x, z, r0, r1, y + y0, y + y1, 10, BZ)
    poly(m, [(x + r * 0.95 * math.cos(a), y - 1.14, z + r * 0.95 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 11)[:-1]], HO, -UP)


def buttress(m, x, z, side, reach=1.6, wide=1.5, h=6.4):
    """A battered buttress against a wall face at x, side its way out along X."""
    b = Mesh()
    prof = [(0.0, -FOOT), (reach, -FOOT), (reach * 0.8, h * 0.62), (reach * 0.25, h), (0.0, h)]
    K.prism(b, [(side * a, y) for a, y in prof], z - wide / 2, z + wide / 2, AW, AD, end=AW)
    put(m, b, None, (x, 0.0, 0.0))


def church_body(m, rng, far=False):
    """The church's masonry. The far one keeps its shape and its big openings and leaves out the wear."""
    r = None if far else rng
    skin = CHURCH_SKIN
    x = NAVE - NAVE_T / 2
    # The front, its arched door, the choir's window and the three bells' openings.
    holes = [arch(4.9, 8.3, 0.0, 3.4, 1.7), arch(5.7, 7.5, 6.6, 8.0, 0.9), arch(5.75, 7.45, 11.4, 12.8, 0.85), arch(3.9, 5.0, 10.7, 11.7, 0.55), arch(8.2, 9.3, 10.7, 11.2, 0.5)]
    wall(m, (-6.6, FRONT - 0.8), (6.6, FRONT - 0.8), 1.6, espadana(True), skin, holes, r, foot=-FOOT, cap=0.12)
    # The nave: its left wall nearly whole, its right one breached.
    lights = [arch(s, s + 1.4, 4.9, 6.4, 0.7, 6) for s in (5.5, 14.5, 23.5)]
    wall(m, (-x, CROSS), (-x, FRONT - 1.6), NAVE_T, [(0, 9.6), (6, 9.5), (9, 9.1), (12, 9.4), (17, 9.2), (17.1, 8.5), (21, 8.8), (24, 9.5), (31.4, 9.8)], skin, lights, r, foot=-FOOT)
    wall(m, (x, FRONT - 1.6), (x, CROSS), NAVE_T, [(0, 9.0), (4, 8.4), (8, 7.8), (9.5, 6.2), (11, 4.0), (13, 2.6), (16, 2.0), (18, 3.1), (19.5, 5.2), (21, 6.6), (24, 8.7), (31.4, 9.5)], skin, lights[1:2] + lights[2:], r, foot=-FOOT)
    # The crossing: four thick walls under the dome, a wide arch open to the nave and another to the sanctuary.
    b, mid = 7.6, 0.5 * (CROSS + BACK)
    wall(m, (b, CROSS), (-b, CROSS), 1.4, [(0, 10.0), (15.2, 10.0)], skin, [arch(3.7, 11.5, 0.0, 4.6, 3.9, 12)], r, foot=-FOOT, cap=0.05)
    wall(m, (b, BACK + 0.7), (-b, BACK + 0.7), 1.4, [(0, 10.0), (15.2, 10.0)], skin, [arch(4.2, 11.0, 0.0, 4.4, 3.4, 12)], r, foot=-FOOT, cap=0.05)
    for s in (1, -1):
        ends = [(s * (b - 0.7), CROSS - 0.7), (s * (b - 0.7), BACK + 1.4)]
        wall(m, *(ends if s > 0 else ends[::-1]), 1.4, [(0, 10.0), (11.9, 10.0)], skin, [arch(5.0, 6.9, 5.2, 7.0, 0.95, 8)], r, foot=-FOOT, cap=0.05)
    # The flat between the walls and the drum, then the drum and the dome, a third of it fallen in.
    n, rd = 16, 6.3
    ring = [(rd * math.cos(2 * math.pi * i / n), rd * math.sin(2 * math.pi * i / n)) for i in range(n)]
    square = lambda a, c: (a * b / max(abs(a), abs(c)), c * b / max(abs(a), abs(c)))
    for i in range(n):
        (ax, az), (bx, bz) = ring[i], ring[(i + 1) % n]
        (cx, cz), (ex, ez) = square(ax, az), square(bx, bz)
        poly(m, [(ax, 10.0, mid + az), (bx, 10.0, mid + bz), (ex, 10.0, mid + ez), (cx, 10.0, mid + cz)], AM, UP)
        poly(m, [(ax, 9.5, mid + az), (bx, 9.5, mid + bz), (ex, 9.5, mid + ez), (cx, 9.5, mid + cz)], AI, -UP)
        out = V((ax + bx, 0.0, az + bz))
        whole = i not in (0, 1, 15)
        h = 11.7 if whole else 10.7
        if (i % 4) != 2 or not whole or far:
            poly(m, [(ax, 10.0, mid + az), (bx, 10.0, mid + bz), (bx, h, mid + bz), (ax, h, mid + az)], AW, out)
        else:
            face_on(m, ((ax + bx) / 2, 10.9, mid + (az + bz) / 2), out, -1.25, 1.25, -0.9, 0.8, HO, lift=0.0)
        poly(m, [(ax * 0.94, 9.5, mid + az * 0.94), (bx * 0.94, 9.5, mid + bz * 0.94), (bx * 0.94, h, mid + bz * 0.94), (ax * 0.94, h, mid + az * 0.94)], AI, -out)
        poly(m, [(ax, h, mid + az), (bx, h, mid + bz), (bx * 0.94, h, mid + bz * 0.94), (ax * 0.94, h, mid + az * 0.94)], AD, UP)
    lost = {(0, j) for j in range(5)} | {(1, j) for j in range(4)} | {(15, j) for j in range(5)} | {(2, 1), (2, 2), (2, 3), (14, 2), (14, 3), (14, 4), (13, 4), (3, 3), (1, 4), (2, 4)}
    dome(m, 0.0, mid, 11.7, rd, lambda i, j: (i, j) in lost, skin=skin)
    if not far:
        for i in range(0, n, 2):
            a = 2 * math.pi * i / n
            if i not in (0, 2, 14):
                beam(m, (6.45 * math.cos(a), 10.0, mid + 6.45 * math.sin(a)), (6.45 * math.cos(a), 11.9, mid + 6.45 * math.sin(a)), DT, 0.4)
    # The sanctuary's three sides.
    for (p, q), tops in zip((((5.2, BACK), (3.4, BACK - 5.4)), ((3.4, BACK - 5.4), (-3.4, BACK - 5.4)), ((-3.4, BACK - 5.4), (-5.2, BACK))),
                            ([(0, 8.4), (2.5, 7.8), (4.2, 6.1), (5.7, 5.2)], [(0, 5.2), (2.0, 4.1), (4.4, 5.3), (6.8, 6.9)], [(0, 6.9), (3.0, 7.7), (5.7, 8.6)])):
        wall(m, p, q, 1.2, tops, skin, (), r, foot=-FOOT)
    # The sacristy, melted down beside the nave.
    if not far:
        wall(m, (-14.2, CROSS + 9.4), (-NAVE - 0.4, CROSS + 9.4), 0.9, [(0, 1.8), (2, 2.4), (4, 3.6), (7.3, 5.0)], skin, [lintel(3.6, 4.9, 0.0, 2.3)], r, foot=-FOOT)
    wall(m, (-13.8, CROSS + 0.2), (-13.8, CROSS + 9.0), 0.9, [(0, 3.4), (3, 2.0), (6, 1.2), (8.8, 1.8)], skin, (), r, foot=-FOOT)
    wall(m, (-NAVE - 0.4, CROSS - 0.2), (-14.2, CROSS - 0.2), 0.9, [(0, 5.2), (3, 4.4), (5, 4.6), (7.3, 3.4)], skin, (), r, foot=-FOOT)


def tower_whole(m, cx, cz, rng, far=False):
    """The standing bell tower: a battered shaft, a belfry open on four sides, and a small dome with a lantern and a cross."""
    r = TOWER_R
    S.frustum_rect(m, r + 0.3, r + 0.3, r, r, -FOOT, 11.0, AW, cx, cz)
    box(m, cx - r - 0.25, cx + r + 0.25, 11.0, 11.45, cz - r - 0.25, cz + r + 0.25, DT, bottom=True)
    side = [(0, 16.0), (2 * r - 0.6, 16.0)]
    inner = r - 0.3
    tops = [[(0, 16.0), (2 * inner, 16.0)], [(0, 16.0), (2 * inner - 1.4, 16.0)]] * 2
    holes = [[arch(inner - 0.95, inner + 0.95, 11.9, 13.7, 0.95)], [arch(inner - 1.65, inner + 0.25, 11.9, 13.7, 0.95)]] * 2
    ringed(m, cx, cz, inner, 0.7, tops, CHURCH_SKIN, holes, None if far else rng, 11.45)
    box(m, cx - r, cx + r, 16.0, 16.4, cz - r, cz + r, DT, bottom=True)
    dome(m, cx, cz, 16.4, 2.3, lambda i, j: False, squash=1.0, n=10, rings=4, skin=(AW, AI, AD))
    A.frustum(m, cx, cz, 0.55, 0.5, 18.5, 19.7, 8, AW, top=DT)
    beam(m, (cx, 19.7, cz), (cx, 21.4, cz), ST, 0.12)
    beam(m, (cx - 0.5, 20.9, cz), (cx + 0.5, 20.9, cz), ST, 0.12)
    if far:
        return
    bell(m, cx, 15.2, cz)
    beam(m, (cx - inner, 15.35, cz), (cx + inner, 15.35, cz), VG, 0.25)
    for sx, sz in ((-1, 1), (1, 1), (-1, -1), (1, -1)):
        A.frustum(m, cx + sx * (r - 0.35), cz + sz * (r - 0.35), 0.28, 0.02, 16.4, 17.5, 4, DT, phase=45.0)
    for y in (4.2, 7.8):
        face_on(m, (cx, y, cz + r + 0.3 * (1 - y / 11.0) + 0.02), (0, 0, 1), -0.3, 0.3, -0.7, 0.7, HO)
        obox(m, (cx, y, cz + r + 0.3 * (1 - y / 11.0)), (0, 0, 1), -0.55, 0.55, 0.7, 0.95, 0.0, 0.16, DT)


def patches(m, rng, p, q, out, y0, y1, count, k=AD, r=(0.5, 1.4), clear=()):
    """Bare brick showing through the wash on a wall face from p to q (x, z), off the openings clear names as (from, to, low, high)."""
    p, q, out = V((p[0], 0.0, p[1])), V((q[0], 0.0, q[1])), V(out)
    length = float(np.linalg.norm(q - p))
    d = (q - p) / length
    for _ in range(count):
        s = rng.uniform(*r)
        along, y = rng.uniform(1.6 * s, length - 1.6 * s), rng.uniform(y0 + 0.8 * s, y1 - 0.8 * s)
        if any(a - 1.6 * s < along < b + 1.6 * s and lo - 0.9 * s < y < hi + 0.9 * s for a, b, lo, hi in clear):
            continue
        c = p + d * along + UP * y + out * 0.025
        pts = [c + d * s * 1.4 * f * math.cos(a) + UP * s * 0.75 * f * math.sin(a) for a, f in zip(np.linspace(0, 2 * math.pi, 10)[:-1], rng.uniform(0.7, 1.15, 9))]
        poly(m, pts, k, out)


def mission_church():
    """The mission's church, 27 by 53 m: a roofless nave of thick limewashed adobe behind a curved gable front, one bell
    tower whole and one broken off, and a dome over the crossing with a third of its shell fallen in."""
    rng = seeded("mission_church")
    md = Model()
    n, f = md.near, md.far
    church_body(n, rng)
    church_body(f, rng, far=True)
    tower_whole(n, -TOWER_X, TOWER_Z, rng)
    tower_whole(f, -TOWER_X, TOWER_Z, rng, far=True)
    r = TOWER_R
    stump = [[(0, 9.6), (1.5, 9.2), (3.0, 7.9), (4.4, 7.0), (5.6, 6.2)], [(0, 6.2), (1.6, 5.2), (3.6, 4.6)], [(0, 4.4), (2.2, 5.4), (4.2, 7.4), (5.6, 8.4)], [(0, 8.4), (1.8, 9.1), (3.6, 9.7)]]
    for m in (n, f):
        ringed(m, TOWER_X, TOWER_Z, r + 0.1, 1.0, stump, CHURCH_SKIN, ([], [], [], []), rng if m is n else None, -FOOT)
        poly(m, [(TOWER_X - r, 3.9, TOWER_Z - r), (TOWER_X + r, 3.9, TOWER_Z - r), (TOWER_X + r, 3.9, TOWER_Z + r), (TOWER_X - r, 3.9, TOWER_Z + r)], AM, UP)
        poly(m, [(-NAVE + 1, 0.05, CROSS), (NAVE - 1, 0.05, CROSS), (NAVE - 1, 0.05, FRONT - 1.6), (-NAVE + 1, 0.05, FRONT - 1.6)], AM, UP)
        poly(m, [(-6.2, 0.05, BACK), (6.2, 0.05, BACK), (6.2, 0.05, CROSS), (-6.2, 0.05, CROSS)], AM, UP)
        # A stretch of the flat earth roof still up behind the front.
        ragged = [(-5.2, 18.4), (5.2, 18.4), (5.2, 15.8), (3.1, 14.6), (2.0, 12.3), (-0.8, 11.9), (-2.2, 9.6), (-5.2, 8.8)]
        poly(m, [(x, 8.95, z) for x, z in ragged], AM, UP)
        poly(m, [(x, 8.6, z) for x, z in ragged], VG, -UP)
        for (ax, az), (bx, bz) in zip(ragged[2:], ragged[3:]):
            poly(m, [(ax, 8.6, az), (bx, 8.6, bz), (bx, 8.95, bz), (ax, 8.95, az)], AM, (0, 0, -1))
    # The front's stonework: pilasters either side of the door, their entablature, the arch's ring and three niches.
    z = FRONT
    for x in (-3.9, -2.5, 2.5, 3.9):
        box(n, x - 0.28, x + 0.28, 0.0, 5.7, z, z + 0.3, DT)
        box(n, x - 0.4, x + 0.4, 0.0, 0.8, z, z + 0.42, DT)
        box(n, x - 0.38, x + 0.38, 5.45, 5.75, z, z + 0.4, DT, bottom=True)
    box(n, -4.5, 4.5, 5.75, 6.15, z, z + 0.45, DT, bottom=True)
    box(f, -4.5, 4.5, 5.75, 6.15, z, z + 0.45, DT, bottom=True)
    box(n, -6.6, 5.6, 9.75, 10.0, z, z + 0.3, DT, bottom=True)
    S.voussoirs(n, [(1.7 * math.cos(a), 3.4 + 1.7 * math.sin(a)) for a in np.linspace(math.pi, 0, 10)], (0.0, 3.4), z, (0.45,), (0.16,), DT, key=(0.6, 0.24))
    for x in (-3.2, 3.2):
        face_on(n, (x, 3.2, z), (0, 0, 1), -0.42, 0.42, -0.9, 0.9, HO, lift=0.02)
        obox(n, (x, 2.2, z), (0, 0, 1), -0.5, 0.5, 0.0, 0.14, 0.0, 0.2, DT)
    patches(n, rng, (-6.4, z), (-4.6, z), (0, 0, 1), 0.3, 9.0, 2, r=(0.4, 0.6))
    patches(n, rng, (4.4, z), (6.5, z), (0, 0, 1), 0.3, 8.0, 3, r=(0.4, 0.7))
    patches(n, rng, (-NAVE, CROSS + 9.5), (-NAVE, FRONT - 6), (-1, 0, 0), 0.0, 8.2, 14, clear=[(5.0, 6.4, 4.9, 7.1), (14.0, 15.4, 4.9, 7.1)])
    patches(n, rng, (NAVE, -2.5), (NAVE, CROSS + 0.2), (1, 0, 0), 0.0, 6.8, 5, clear=[(2.6, 4.0, 4.9, 7.1)])
    patches(n, rng, (7.6, CROSS), (7.6, BACK), (1, 0, 0), 0.0, 9.0, 9, clear=[(5.7, 7.6, 5.2, 8.0)])
    patches(n, rng, (-7.6, CROSS), (-7.6, BACK), (-1, 0, 0), 0.0, 9.0, 7, clear=[(6.3, 8.5, 5.2, 8.0)])
    for s, zs in ((-1, (1.0, 7.0)), (1, (-9.0, 11.5))):
        for zb in zs:
            buttress(n, s * NAVE, zb, s)
            buttress(f, s * NAVE, zb, s)
    bell(n, 0.0, 13.5, FRONT - 0.8, r=0.5)
    # The roof's beams: some still across the nave, some down on its floor.
    for i, zb in enumerate(np.arange(CROSS + 1.6, 9.0, 1.75)):
        at = float(np.interp(FRONT - 1.6 - zb, [9, 11, 13, 16, 19.5, 21, 24], [7.8, 4.0, 2.6, 2.0, 5.2, 6.6, 8.7]))
        if at > 8.4:
            beam(n, (-5.4, 8.4, zb), (5.4, 8.4, zb), VG, 0.34)
            beam(f, (-5.4, 8.4, zb), (5.4, 8.4, zb), VG, 0.34)
        elif i % 3 != 1:
            beam(n, (-5.4, 8.2, zb), (rng.uniform(1.0, 4.8), rng.uniform(0.3, 1.4), zb + rng.uniform(-1.5, 1.5)), VG, 0.34)
    for _ in range(7):
        put(n, A.lay(K.plank(VG, rng.uniform(3, 7), 0.32, 0.32, None, (0, 0, 0)), rot(0, rng.uniform(-70, 70), rng.uniform(-7, 7)), (rng.uniform(-2, 3), 0.3, rng.uniform(-10, 8))))
    heaps(n, rng, AM, (-4.0, 4.0, CROSS + 2, 6.0), 9, (1.2, 2.4), (0.4, 1.2))
    heaps(n, rng, AM, (1.0, 5.0, -20.0 - 3, -20.0 + 3), 5, (1.4, 2.6), (0.8, 2.0))
    heaps(n, rng, AM, (6.0, 9.5, -1.0, 6.5), 5, (1.4, 2.8), (0.8, 1.9))
    heaps(n, rng, AD, (TOWER_X + 2.0, TOWER_X + 5.0, TOWER_Z - 4.0, TOWER_Z + 3.0), 6, (1.4, 2.6), (0.7, 2.0))
    blocks(n, rng, AW, (TOWER_X + 2.0, TOWER_X + 6.0, TOWER_Z - 5.0, TOWER_Z + 4.0), 9, (0.6, 1.6))
    blocks(n, rng, AW, (6.8, 9.5, -2.0, 6.0), 7, (0.5, 1.4))
    for p, q, out in (((-NAVE, CROSS + 9.6), (-NAVE, FRONT - 5.8), (-1, 0)), ((7.6, CROSS), (7.6, BACK), (1, 0)), ((-7.6, BACK), (-7.6, CROSS - 1), (-1, 0)),
                      ((5.6, BACK), (3.6, BACK - 6), (1, -0.3)), ((3.6, BACK - 6), (-3.6, BACK - 6), (0, -1)), ((-14.25, CROSS), (-14.25, CROSS + 9), (-1, 0)),
                      ((-14.2, CROSS - 0.65), (-7.0, CROSS - 0.65), (0, -1)), ((-5.2, CROSS + 1), (-5.2, 14), (1, 0)), ((TOWER_X - 2.8, TOWER_Z + 2.9), (TOWER_X + 2.9, TOWER_Z + 2.9), (0, 1))):
        drift(n, rng, p, q, out, AM)
    x = NAVE - NAVE_T / 2
    mid = 0.5 * (CROSS + BACK)
    md.cols += [col_box(-TOWER_X - 3.1, -TOWER_X + 3.1, -FOOT, 16.4, TOWER_Z - 3.1, TOWER_Z + 3.1), col_cyl(-TOWER_X, TOWER_Z, 2.3, 16.4, 18.7), col_cyl(-TOWER_X, TOWER_Z, 0.6, 18.7, 21.4),
                col_box(TOWER_X - 2.9, TOWER_X + 2.9, -FOOT, 7.0, TOWER_Z - 2.9, TOWER_Z + 2.9),
                col_box(-6.6, -1.7, -FOOT, 11.5, FRONT - 1.6, FRONT), col_box(1.7, 6.6, -FOOT, 11.0, FRONT - 1.6, FRONT), col_box(-3.4, 3.0, 5.1, 14.6, FRONT - 1.6, FRONT),
                wall_col((-x, CROSS), (-x, FRONT - 1.6), NAVE_T, 9.3), wall_col((x, FRONT - 1.6), (x, 9.5), NAVE_T, 8.3), wall_col((x, 9.5), (x, -1.5), NAVE_T, 3.0), wall_col((x, -1.5), (x, CROSS), NAVE_T, 8.4),
                col_box(-5.4, 5.4, 8.5, 9.0, 12.0, 18.4), col_box(-7.6, 7.6, 8.6, 11.7, BACK, CROSS), col_box(-7.6, -6.2, -FOOT, 8.6, BACK, CROSS), col_box(6.2, 7.6, -FOOT, 8.6, BACK, CROSS),
                S.col_frustum_rect(6.2, 6.2, 2.4, 2.4, 11.7, 17.0, 0.0, mid), col_box(-5.4, 5.4, -FOOT, 6.4, BACK - 6.0, BACK),
                col_box(-14.3, -13.3, -FOOT, 2.4, CROSS, CROSS + 9.4), col_box(-14.3, -6.5, -FOOT, 4.4, CROSS - 0.7, CROSS + 0.3)]
    # The wreck: every wall down to ragged stubs over their own fallen brick.
    W, F = md.wreck, md.wreck_far
    rw = seeded("mission_church_wreck")
    low = lambda length, hi=3.6, lo=0.5: worn_top(rw, length, hi, lo)
    for m, rr in ((W, rw), (F, None)):
        wall(m, (-6.6, FRONT - 0.8), (6.6, FRONT - 0.8), 1.6, low(13.2, 5.0), CHURCH_SKIN, [lintel(4.9, 8.3, 0.0, 9.0)], rr)
        wall(m, (-x, CROSS), (-x, FRONT - 1.6), NAVE_T, low(31.4), CHURCH_SKIN, (), rr)
        wall(m, (x, FRONT - 1.6), (x, CROSS), NAVE_T, low(31.4, 2.6), CHURCH_SKIN, (), rr)
        ringed(m, 0.0, mid, 7.6, 1.4, [low(15.2, 5.5), low(12.4), low(15.2, 5.5), low(12.4)], CHURCH_SKIN, ([lintel(3.7, 11.5, 0.0, 9.0)], [], [lintel(4.2, 11.0, 0.0, 9.0)], []), rr, 0.0)
        for s in (-1, 1):
            ringed(m, s * TOWER_X, TOWER_Z, r + 0.2, 1.0, [low(6.0, 5.0, 1.0) for _ in range(4)], CHURCH_SKIN, ([], [], [], []), rr, 0.0)
        A.heap(m, AM, 0.0, mid, 6.5, 3.2, rw, n=12)
        A.heap(m, AM, -TOWER_X, TOWER_Z, 4.6, 3.0, rw, n=10)
        A.heap(m, AM, TOWER_X, TOWER_Z, 4.4, 2.4, rw, n=10)
    heaps(W, rw, AM, (-8.0, 8.0, BACK, FRONT + 2.0), 24, (1.4, 3.0), (0.6, 1.8))
    heaps(W, rw, AD, (-TOWER_X - 4, TOWER_X + 4, TOWER_Z - 4, TOWER_Z + 6.0), 10, (1.2, 2.2), (0.5, 1.3))
    blocks(W, rw, AW, (-13.0, 13.0, FRONT - 6.0, FRONT + 7.0), 24, (0.7, 2.2), tilt=30)
    blocks(W, rw, AW, (-9.0, 9.0, BACK - 4.0, FRONT - 6.0), 24, (0.6, 1.9), tilt=30)
    for _ in range(10):
        put(W, A.lay(K.plank(VG, rw.uniform(3, 8), 0.34, 0.34, None, (0, 0, 0)), rot(0, rw.uniform(-80, 80), rw.uniform(-12, 12)), (rw.uniform(-4, 4), 0.8, rw.uniform(CROSS, FRONT - 3))))
    md.debris += stones(rw, (-9, 9, -20, 18), AW, 7, (0.9, 1.9)) + stones(rw, (-9, 9, -20, 18), AD, 7, (0.7, 1.5))
    md.wreck_cols += [col_box(-7.0, 7.0, 0.0, 1.8, BACK, FRONT), col_box(-TOWER_X - 3.2, -TOWER_X + 3.2, 0.0, 2.6, TOWER_Z - 3.2, TOWER_Z + 3.2), col_box(TOWER_X - 3.2, TOWER_X + 3.2, 0.0, 2.2, TOWER_Z - 3.2, TOWER_Z + 3.2)]
    return md


# ---- the mission's quadrangle

RANGE_SKIN = (AW, AI, AD)
ARCADE_Z, CELL_Z, REAR_Z = 3.6, 0.0, -5.2


def arcade_arches(half=1.35, spring=2.3):
    return [arch(c - half, c + half, -0.02, spring, half) for c in (2.0, 6.0, 10.0, 14.0)]


def range_bay(m, rng, tops, holes=True):
    """A quadrangle bay's four walls: the arcade, the cells' front and back and the two cross walls, on the top lines tops."""
    h = BAY / 2
    front, mid, back, cross = tops
    cells = [lintel(2.6, 3.8, -0.02, 2.3), lintel(5.4, 6.4, 1.2, 2.2), lintel(10.4, 11.6, -0.02, 2.3), lintel(13.2, 14.2, 1.2, 2.2)] if holes else []
    wall(m, (-h, ARCADE_Z), (h, ARCADE_Z), 0.85, front, RANGE_SKIN, arcade_arches(), rng, foot=-FOOT, step=20.0)
    wall(m, (-h, CELL_Z), (h, CELL_Z), 0.8, mid, RANGE_SKIN, cells, rng, foot=-FOOT)
    wall(m, (h, REAR_Z), (-h, REAR_Z), 0.8, back, RANGE_SKIN, [lintel(3.6, 4.3, 2.0, 2.8), lintel(11.6, 12.3, 2.0, 2.8)] if holes else [], rng, foot=-FOOT)
    for x in (-h + 0.35, 0.0):
        wall(m, (x, REAR_Z + 0.4), (x, CELL_Z - 0.4), 0.7, cross, (AI, AI, AD), (), rng, foot=-FOOT, ends=(False, False))


def range_cols(md, front, back):
    h = BAY / 2
    md.cols += [wall_col((-h, ARCADE_Z), (h, ARCADE_Z), 0.85, front), wall_col((-h, CELL_Z), (h, CELL_Z), 0.8, front), wall_col((h, REAR_Z), (-h, REAR_Z), 0.8, back)]


def range_wreck(md, name):
    rng = seeded(name + "_wreck")
    h = BAY / 2
    for m, r in ((md.wreck, rng), (md.wreck_far, None)):
        low = lambda hi: worn_top(rng, BAY, hi, 0.2, 1.8)
        range_bay(m, r, (low(1.7), low(1.9), low(1.5), [(0, 0.8), (4.4, 1.1)]), holes=False)
    heaps(md.wreck, rng, AM, (-h + 1, h - 1, REAR_Z, ARCADE_Z + 1.2), 12, (1.2, 2.4), (0.4, 1.2))
    blocks(md.wreck, rng, AW, (-h + 1, h - 1, REAR_Z - 1, ARCADE_Z + 3.0), 12, (0.6, 1.6), tilt=28)
    for _ in range(4):
        put(md.wreck, A.lay(K.plank(VG, rng.uniform(2.5, 5), 0.24, 0.24, None, (0, 0, 0)), rot(0, rng.uniform(0, 180), rng.uniform(-10, 10)), (rng.uniform(-6, 6), 0.4, rng.uniform(-4, 3))))
    md.debris += stones(rng, (-6, 6, -4, 4), AW, 3) + stones(rng, (-6, 6, -4, 4), AD, 3)
    md.wreck_cols.append(col_box(-h, h, 0.0, 1.0, REAR_Z - 0.4, ARCADE_Z + 0.4))


def mission_arcade():
    """A bay of the mission's quadrangle, 16 m: an arcade of four arches under what is left of its tiled lean-to, and a row
    of cells behind it with their roof gone."""
    rng = seeded("mission_arcade")
    md = Model()
    h = BAY / 2
    tops = ([(0, 4.5), (12.1, 4.5), (13.2, 4.2), (16, 4.0)], [(0, 5.4), (8, 5.4), (10, 5.0), (12, 4.3), (16, 4.7)], [(0, 3.4), (3, 4.1), (6, 3.0), (6.1, 2.2), (9, 2.6), (12, 3.8), (16, 3.5)], [(0, 3.2), (2.2, 2.6), (4.4, 4.6)])
    range_bay(md.near, rng, tops)
    range_bay(md.far, None, tops)
    # The lean-to over the walk: tiles on the left, bare rafters where they slid off.
    a, b = V((0, 5.25, CELL_Z + 0.3)), V((0, 4.28, ARCADE_Z + 0.95))
    edge = [(-h, 0), (2.9, 0), (3.6, 0.35), (2.2, 0.4), (2.5, 0.72), (0.9, 0.78), (1.3, 1), (-h, 1)]
    for m in (md.near, md.far):
        poly(m, [a * (1 - f) + b * f + V((x, 0.1, 0)) for x, f in edge], RT, (0, 1, 0.3))
        poly(m, [a * (1 - f) + b * f + V((x, -0.02, 0)) for x, f in edge], VG, (0, -1, -0.3))
        for (xa, fa), (xb, fb) in zip(edge[1:], edge[2:]):
            low = [a * (1 - f) + b * f + V((x, -0.02, 0)) for x, f in ((xa, fa), (xb, fb))]
            poly(m, [low[0], low[1], low[1] + UP * 0.12, low[0] + UP * 0.12], RT, (1, 0, 0.4))
    for x in np.arange(-h + 0.5, h, 1.5):
        beam(md.near, a + V((x, -0.16, -0.3)), b + V((x, -0.16, -0.1 if x > 1 else 0.0)), VG, 0.18)
    # The cells' beam ends, and one or two still across.
    for x in np.arange(-h + 1.2, 1.0, 1.6):
        beam(md.near, (x, 3.05, REAR_Z), (x, 4.6, CELL_Z + 0.75), VG, 0.22)
    n = md.near
    poly(n, [(-h, 0.12, CELL_Z), (h, 0.12, CELL_Z), (h, 0.12, ARCADE_Z), (-h, 0.12, ARCADE_Z)], DT, UP)
    poly(n, [(-h, 0.05, REAR_Z), (h, 0.05, REAR_Z), (h, 0.05, CELL_Z), (-h, 0.05, CELL_Z)], AM, UP)
    for c in (-8.0, -4.0, 0.0, 4.0, 8.0):
        # A pier's plinth and its impost, half ones at the bay's ends.
        x0, x1 = max(c - 0.72, -h), min(c + 0.72, h)
        box(n, x0, x1, 0.0, 0.35, ARCADE_Z - 0.5, ARCADE_Z + 0.5, DT)
        box(n, x0, x1, 2.2, 2.34, ARCADE_Z - 0.5, ARCADE_Z + 0.5, DT, bottom=True)
    patches(n, rng, (-h, ARCADE_Z + 0.425), (h, ARCADE_Z + 0.425), (0, 0, 1), 3.4, 4.4, 2, r=(0.35, 0.5))
    patches(n, rng, (-h, CELL_Z + 0.4), (h, CELL_Z + 0.4), (0, 0, 1), 0.0, 3.6, 9, r=(0.4, 0.8), clear=[(2.6, 3.8, 0.0, 2.3), (5.4, 6.4, 1.2, 2.2), (10.4, 11.6, 0.0, 2.3), (13.2, 14.2, 1.2, 2.2)])
    patches(n, rng, (h, REAR_Z - 0.4), (-h, REAR_Z - 0.4), (0, 0, -1), 0.0, 1.95, 6, r=(0.4, 0.9))
    heaps(n, rng, AM, (-h + 1.5, h - 1.5, REAR_Z + 1, CELL_Z - 1), 5, (0.9, 1.8), (0.4, 1.0))
    heaps(n, rng, RT, (3.0, 7.0, CELL_Z + 1.2, ARCADE_Z + 1.0), 3, (0.8, 1.4), (0.3, 0.6))
    drift(n, rng, (-h, REAR_Z - 0.4), (h, REAR_Z - 0.4), (0, -1), AM, 0.8, 1.3)
    range_cols(md, 4.6, 3.4)
    range_wreck(md, "mission_arcade")
    return md


def mission_cells():
    """The quadrangle's bay fallen further, 16 m: one arch still up among the arcade's stumps, the cells melted to low
    walls with a doorway here and there."""
    rng = seeded("mission_cells")
    md = Model()
    h = BAY / 2
    tops = ([(0, 2.2), (0.8, 1.5), (3.6, 1.4), (4.4, 2.9), (6, 4.4), (8.1, 4.5), (8.6, 3.4), (8.62, 2.0), (9.4, 1.6), (12.0, 1.0), (13.0, 1.9), (14.5, 0.9), (16, 1.7)],
            [(0, 3.3), (2.2, 3.9), (4.2, 3.6), (6.2, 2.0), (9, 1.3), (11, 2.2), (12.4, 3.1), (14, 1.6), (16, 2.1)],
            [(0, 1.5), (3, 0.9), (6, 1.8), (9, 2.9), (12, 2.4), (16, 2.6)], [(0, 1.8), (2.2, 1.0), (4.4, 2.0)])
    range_bay(md.near, rng, tops)
    range_bay(md.far, None, tops)
    n = md.near
    poly(n, [(-h, 0.05, REAR_Z), (h, 0.05, REAR_Z), (h, 0.05, ARCADE_Z), (-h, 0.05, ARCADE_Z)], AM, UP)
    heaps(n, rng, AM, (-h + 1.5, h - 1.5, REAR_Z + 1, ARCADE_Z), 11, (1.0, 2.2), (0.4, 1.3))
    heaps(n, rng, RT, (-h + 1.5, h - 1.5, CELL_Z + 1, ARCADE_Z + 1.5), 3, (0.7, 1.2), (0.25, 0.5))
    blocks(n, rng, AW, (-h + 1.5, h - 1.5, CELL_Z + 1, ARCADE_Z + 2.5), 7, (0.5, 1.2))
    for _ in range(4):
        put(n, A.lay(K.plank(VG, rng.uniform(2.5, 5), 0.24, 0.24, None, (0, 0, 0)), rot(0, rng.uniform(0, 180), rng.uniform(-9, 9)), (rng.uniform(-6, 6), 0.4, rng.uniform(-4, 2))))
    for z, s in ((REAR_Z - 0.4, -1), (ARCADE_Z + 0.4, 1)):
        drift(n, rng, (-h, z), (h, z), (0, s), AM, 0.8, 1.4)
    range_cols(md, 1.6, 1.4)
    range_wreck(md, "mission_cells")
    return md


def bay_top(rng, high, low):
    """A free-standing wall bay's top line: worn between low and high, both ends at one height so two bays meet."""
    return [(0, high * 0.8)] + [(s, y) for s, y in worn_top(rng, BAY, high, low, 2.6) if 1.0 < s < BAY - 1.0] + [(BAY, high * 0.8)]


def mission_wall():
    """A bay of the mission's corral wall, 16 m of adobe worn down between one and two and a half metres."""
    rng, md, h, t = seeded("mission_wall"), Model(), BAY / 2, 0.95
    tops = bay_top(rng, 2.5, 0.9)
    for m, r in ((md.near, rng), (md.far, None)):
        wall(m, (-h, 0.0), (h, 0.0), t, tops, (AW, AW, AD), (), r, foot=-FOOT, cap=0.3)
    for s in (-1, 1):
        drift(md.near, rng, (-h, s * t / 2), (h, s * t / 2), (0, s), AM, 0.8, 1.3)
        drift(md.far, seeded("mission_wall_far"), (-h, s * t / 2), (h, s * t / 2), (0, s), AM, 0.8, 1.3, 5.0)
    md.cols.append(col_box(-h, h, -FOOT, 1.8, -t / 2, t / 2))
    rw = seeded("mission_wall_wreck")
    for m, r in ((md.wreck, rw), (md.wreck_far, None)):
        wall(m, (-h, 0.0), (h, 0.0), t, worn_top(rw, BAY, 0.9, 0.1, 1.6), (AW, AW, AD), (), r, cap=0.1)
    heaps(md.wreck, rw, AM, (-h + 1, h - 1, -1.2, 1.2), 9, (0.9, 1.8), (0.3, 0.8))
    blocks(md.wreck, rw, AD, (-h + 1, h - 1, -2.4, 2.4), 8, (0.4, 1.0), tilt=28)
    md.debris += stones(rw, (-6, 6, -1, 1), AD, 4, (0.5, 1.0))
    md.wreck_cols.append(col_box(-h, h, 0.0, 0.6, -t / 2, t / 2))
    return md


def mission_well():
    """The courtyard's well: a round curb on two steps, two adobe posts with a beam between and a bucket on its rope."""
    rng = seeded("mission_well")
    md = Model()
    n, f = md.near, md.far
    for m, k in ((n, 16), (f, 8)):
        cylinder(m, 0, 0, 3.4, -0.3, 0.25, k, DT, top=DT)
        cylinder(m, 0, 0, 2.6, 0.25, 0.5, k, DT, top=DT)
        cylinder(m, 0, 0, 1.5, 0.5, 1.45, k, DT, inner=AI)
        poly(m, [(1.42 * math.cos(a), 0.7, 1.42 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, k + 1)[:-1]], HO, UP)
        for s in (-1, 1):
            S.frustum_rect(m, 0.45, 0.55, 0.33, 0.4, 0.5, 3.6, AW, cx=s * 2.05, top=AD)
        beam(m, (-2.5, 3.5, 0), (2.5, 3.5, 0), VG, 0.26)
    ring = [(1.5 * math.cos(a), 1.5 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 17)[:-1]]
    for (ax, az), (bx, bz) in zip(ring, ring[1:] + ring[:1]):
        poly(n, [(ax, 1.45, az), (bx, 1.45, bz), (bx * 0.94, 1.45, bz * 0.94), (ax * 0.94, 1.45, az * 0.94)], DT, UP)
    beam(n, (0.2, 3.4, 0), (0.2, 1.95, 0), VG, 0.04)
    cylinder(n, 0.2, 0, 0.24, 1.5, 1.95, 8, VG, top=HO, bottom=VG)
    blocks(n, rng, DT, (2.8, 4.4, -1.5, 2.0), 3, (0.4, 0.8))
    md.cols += [col_cyl(0, 0, 1.6, -0.3, 1.5), col_box(-2.5, -1.6, 0.0, 3.6, -0.5, 0.5), col_box(1.6, 2.5, 0.0, 3.6, -0.5, 0.5)]
    for m, r in ((md.wreck, rng), (md.wreck_far, rng)):
        cylinder(m, 0, 0, 3.4, -0.3, 0.2, 12, DT, top=AM)
        cylinder(m, 0, 0, 1.5, 0.2, 0.9, 12, DT, inner=AI, tops=[r.uniform(0.3, 1.1) for _ in range(12)])
        A.heap(m, AM, 0.6, 0.4, 1.8, 0.8, r, n=9, y=0.15)
    blocks(md.wreck, rng, DT, (-3.5, 3.5, -3.5, 3.5), 9, (0.4, 0.9), tilt=28)
    put(md.wreck, A.lay(K.plank(VG, 4.6, 0.26, 0.26, None, (0, 0, 0)), rot(0, 35, 5), (1.0, 0.2, 2.0)))
    md.debris += stones(rng, (-2, 2, -2, 2), DT, 4, (0.4, 0.8))
    md.wreck_cols.append(col_cyl(0, 0, 1.6, 0.0, 0.8))
    return md


def mission_cross():
    """The mission's timber cross, 7 m tall and leaning, on three worn steps."""
    rng = seeded("mission_cross")
    md = Model()
    for m in (md.near, md.far):
        for i in range(3):
            r = 2.4 - 0.7 * i
            box(m, -r, r, -0.4 if i == 0 else 0.45 * i, 0.45 * (i + 1), -r, r, AW)
        tree = Mesh()
        beam(tree, (0, 1.2, 0), (0, 8.2, 0), VG, 0.36)
        beam(tree, (-1.7, 6.5, 0), (1.7, 6.5, 0), VG, 0.32)
        put(m, tree, rot(rx=2.0, rz=4.0))
    for s in (-1, 1):
        drift(md.near, rng, (-2.4, s * 2.4), (2.4, s * 2.4), (0, s), AM, 0.35, 0.8, 1.2)
        drift(md.near, rng, (s * 2.4, -2.4), (s * 2.4, 2.4), (s, 0), AM, 0.35, 0.8, 1.2)
    md.cols += [col_box(-2.4, 2.4, -0.4, 0.9, -2.4, 2.4), col_box(-0.6, 0.3, 0.9, 8.2, -0.3, 0.5)]
    for m in (md.wreck, md.wreck_far):
        box(m, -2.4, 2.4, -0.4, 0.4, -2.4, 2.4, AW, top=False)
        poly(m, [(-2.4, 0.4, -2.4), (2.4, 0.4, -2.4), (2.4, 0.4, 2.4), (-2.4, 0.4, 2.4)], AM, UP)
        A.heap(m, AM, 0.2, 0.0, 1.7, 1.1, rng, n=9, y=0.3)
        beam(m, (0.4, 0.7, 0.2), (6.6, 0.25, 3.0), VG, 0.36)
        beam(m, (4.4, 0.3, 4.2), (5.9, 0.6, 0.9), VG, 0.32)
    md.debris += stones(rng, (-2, 2, -2, 2), AW, 3, (0.5, 0.9))
    md.wreck_cols.append(col_box(-2.4, 2.4, 0.0, 0.7, -2.4, 2.4))
    return md


# ---- the temple

TIERS, TIER_H = (30.0, 26.0, 22.0, 18.0, 14.0, 10.5), 3.6
PYRAMID_TOP = TIER_H * len(TIERS)
# The stair's foot, metres before the pyramid's middle, and its run a metre of rise: it clears every tier's edge.
STAIR_FOOT, STAIR_RUN, STAIR_HALF = 34.4, 19.5 / 18.0, 5.0
STONE = (TS, TD, TP)
# The fallen corner's cone: its middle, height and radius.
SLUMP = (19.5, -19.5, 14.5, 23.0)


def slump_at(x, z):
    """The rubble's height at a point: a blunt cone whose foot runs out in lobes."""
    cx, cz, h, r = SLUMP
    a = math.atan2(z - cz, x - cx)
    r *= 1.0 + 0.13 * math.sin(3 * a + 0.6) + 0.07 * math.sin(7 * a + 2.0)
    f = math.hypot(x - cx, z - cz) / r
    return h * min(0.84 - 0.15 * f, max(1.0 - f, 0.0) ** 1.12) if f < 1.0 else -4.0 * (f - 1.0)


def fringe(m, rng, p, q, out, y, k=None, drop=(0.5, 2.6), share=0.6, step=0.55):
    """Creepers hanging over an edge from p to q (x, z) at height y: rounded curtains with a ragged hem against the face
    below, and a mat of them on the level behind it."""
    p, q, out = V((p[0], 0.0, p[1])), V((q[0], 0.0, q[1])), V((out[0], 0.0, out[1]))
    length = float(np.linalg.norm(q - p))
    d, s, on = (q - p) / length, 0.0, rng.uniform() < share
    while s < length - 2 * step:
        end = min(s + (rng.uniform(2.0, 7.0) if on else rng.uniform(1.5, 6.0) * (1 - share) / 0.5), length)
        if on and end - s > 2 * step:
            kind = k if k is not None else CR if rng.uniform() < 0.7 else MO
            cuts = np.linspace(s, end, max(3, int((end - s) / step) + 1))
            deep = rng.uniform(0.45, 1.0) * drop[1]
            swell = [max(math.sin(math.pi * (c - s) / (end - s)), 0.0) ** 0.6 for c in cuts]
            hang = [0.06 + max(drop[0] * w, deep * w * rng.uniform(0.45, 1.0)) for w in swell]
            back = [0.1 + 0.6 * drop[1] * w * rng.uniform(0.5, 1.0) for w in swell]
            for i in range(len(cuts) - 1):
                a, b = (p + d * cuts[j] + out * 0.14 + UP * (y + 0.05) for j in (i, i + 1))
                poly(m, [a, b, b - UP * hang[i + 1], a - UP * hang[i]], kind, out)
                poly(m, [a, b, b - out * back[i + 1] + UP * 0.05, a - out * back[i] + UP * 0.05], kind, UP)
        s, on = end, not on


def growth(m, rng, rect, y, count, r=(0.8, 2.4), k=None):
    """Moss and grass in flat patches on a level."""
    x0, x1, z0, z1 = rect
    for _ in range(count):
        s = rng.uniform(*r)
        cx, cz = rng.uniform(x0, x1), rng.uniform(z0, z1)
        pts = [(min(max(cx + s * 1.2 * f * math.cos(a), x0), x1), y, min(max(cz + s * f * math.sin(a), z0), z1)) for a, f in zip(np.linspace(0, 2 * math.pi, 10)[:-1], rng.uniform(0.65, 1.15, 9))]
        poly(m, pts, k or (MO if rng.uniform() < 0.6 else CR), UP)


def pyramid_shrine(m, rng, far=False):
    """The roofless shrine on the pyramid: a cella behind three doorways, half its sloped roof and a broken roof comb."""
    y = PYRAMID_TOP
    r = None if far else rng
    z0 = -1.5
    box(m, -8.6, 8.6, y - 0.4, y + 0.9, z0 - 6.4, z0 + 6.4, TS)
    f = y + 0.9
    x, z = 7.4, 5.2
    doors = [lintel(c - 0.95, c + 0.95, f - 0.02, f + 3.4) for c in (2.6, 7.4, 12.2)]
    wall(m, (-x, z0 + z - 0.7), (x, z0 + z - 0.7), 1.4, [(0, f + 5.4), (9.4, f + 5.4), (10.5, f + 4.9), (13.6, f + 4.5), (14.8, f + 3.9)], STONE, doors, r, foot=f, cap=0.08)
    wall(m, (x - 0.7, z0 + z - 1.4), (x - 0.7, z0 - z + 1.4), 1.4, [(0, f + 3.9), (3, f + 2.8), (5.5, f + 2.0), (7.6, f + 2.6)], STONE, (), r, foot=f, cap=0.08)
    wall(m, (x, z0 - z + 0.7), (-x, z0 - z + 0.7), 1.4, [(0, f + 2.6), (3, f + 3.9), (5, f + 5.4), (14.8, f + 5.4)], STONE, (), r, foot=f, cap=0.08)
    wall(m, (-x + 0.7, z0 - z + 1.4), (-x + 0.7, z0 + z - 1.4), 1.4, [(0, f + 5.4), (7.6, f + 5.4)], STONE, (), r, foot=f, cap=0.08)
    # The roof stands over the left half: sloped slabs up to a flat, cut off ragged.
    e, top = f + 5.4, f + 7.6
    cut = 1.9
    for s in (1, -1):
        poly(m, [(-x - 0.3, e, z0 + s * (z + 0.3)), (cut, e, z0 + s * (z + 0.3)), (cut - 0.8, top, z0 + s * 2.4), (-x + 2.4, top, z0 + s * 2.4)], TP, (0, 1, s))
    poly(m, [(-x - 0.3, e, z0 - z - 0.3), (-x - 0.3, e, z0 + z + 0.3), (-x + 2.4, top, z0 + 2.4), (-x + 2.4, top, z0 - 2.4)], TP, (-1, 1, 0))
    poly(m, [(-x + 2.4, top, z0 - 2.4), (cut - 0.8, top, z0 - 2.4), (cut - 0.8, top, z0 + 2.4), (-x + 2.4, top, z0 + 2.4)], MO, UP)
    poly(m, [(cut, e, z0 - z - 0.3), (cut, e, z0 + z + 0.3), (cut - 0.8, top, z0 + 2.4), (cut - 0.8, top, z0 - 2.4)], TD, (1, 0.3, 0))
    poly(m, [(-x, e - 0.02, z0 - z), (cut, e - 0.02, z0 - z), (cut, e - 0.02, z0 + z), (-x, e - 0.02, z0 + z)], TD, -UP)
    # The comb: a pierced slab along the roof's ridge, its far end down.
    slots = [lintel(s, s + 0.75, top + 1.3, top + 2.8) for s in (0.9, 2.5, 4.1)]
    wall(m, (-x + 2.4, z0), (cut - 1.2, z0), 1.1, [(0, top + 4.6), (3.3, top + 4.6), (4.2, top + 3.5), (5.7, top + 2.0)], (TP, TP, TD), slots, r, foot=top - 0.05, cap=0.08)
    if not far:
        for yy, reach in ((f + 5.1, 0.28), (f + 3.75, 0.18)):
            box(m, -x - reach, 1.6, yy, yy + 0.35, z0 + z - 0.02, z0 + z + reach, TP, bottom=True)
            box(m, -x - reach, -x + 0.02, yy, yy + 0.35, z0 - z, z0 + z, TP, bottom=True)
        fringe(m, rng, (-x, z0 + z + 0.2), (1.6, z0 + z + 0.2), (0, 1), e + 0.05, drop=(0.4, 1.6), share=0.45)
        blocks(m, rng, TP, (2.4, 6.8, z0 - 3.8, z0 + 3.4), 9, (0.8, 1.8), y=f, tilt=26)
        growth(m, rng, (2.4, 6.0, z0 - 3.8, z0 + 3.4), f + 0.03, 3, (0.8, 1.4))


def tread(m, rng, x0, x1, y, z0, z1, grown):
    """A tier's level in lengths split by slanting cuts: grass, moss, creepers and bare paving. The top's is paving alone."""
    along = x1 - x0 >= z1 - z0
    lo, hi = (x0, x1) if along else (z0, z1)
    ca = cb = lo
    while ca < hi - 0.01 or cb < hi - 0.01:
        run = rng.uniform(2.5, 8.0) if grown else hi - lo
        na, nb = (hi, hi) if ca + run > hi - 2.0 else (min(ca + run + rng.uniform(-1.4, 1.4), hi), min(cb + run + rng.uniform(-1.4, 1.4), hi))
        k = [SO, MO, CR, PV][int(rng.choice(4, p=(0.42, 0.22, 0.12, 0.24)))] if grown else PV
        pts = [(ca, z0), (na, z0), (nb, z1), (cb, z1)] if along else [(x0, ca), (x0, na), (x1, nb), (x1, cb)]
        poly(m, [(a, y, b) for a, b in pts], k, UP)
        ca, cb = na, nb


def pyramid_body(m, rng, far=False):
    """The tiers, each a worn stone rim round a core, the stair up their front and the fallen corner's cone of rubble."""
    t = 1.5
    stair_z = lambda y: STAIR_FOOT - STAIR_RUN * y
    for i, a in enumerate(TIERS):
        y0, y1 = TIER_H * i, TIER_H * (i + 1)
        foot = -FOOT if i == 0 else y0 - 0.4
        inner = TIERS[i + 1] if i + 1 < len(TIERS) else 0.0
        # The core behind the rim, seen where the rim is broken, and the tread in four strips round the next tier.
        c = a - t + 0.05
        S.frustum_rect(m, c, c, c, c, y0, y1 - 0.3, TD)
        strips = [(-c, c, inner - 0.4, c), (-c, c, -c, -inner + 0.4), (-c, -inner + 0.4, -inner + 0.4, inner - 0.4), (inner - 0.4, c, -inner + 0.4, inner - 0.4)] if inner else [(-c, c, -c, c)]
        for x0, x1, z0, z1 in strips:
            tread(m, seeded("temple_tread_%d_%.1f_%.1f" % (i, x0, z0)), x0, x1, y1 - 0.3, z0, z1, bool(inner))
        length = 2 * a
        for s, (p, q, out) in enumerate((((-a, a - t / 2), (a, a - t / 2), (0, 1)), ((a - t / 2, a - t), (a - t / 2, -a + t), (1, 0)), ((a, -a + t / 2), (-a, -a + t / 2), (0, -1)), ((-a + t / 2, -a + t), (-a + t / 2, a - t), (-1, 0)))):
            run = length if s % 2 == 0 else length - 2 * t
            wear = seeded("temple_pyramid_%d_%d" % (i, s))
            tops, at = [], 0.0
            while at < run:
                h = y1 - (0.0 if wear.uniform() < 0.62 else wear.uniform(0.3, 1.9))
                w = wear.uniform(2.0, 5.5)
                tops += [(at, h), (min(at + w, run) - 0.02, h)]
                at += w
            wall(m, p, q, t, tops, (TS, TD, TP), (), None if far else rng, foot=foot, cap=0.1, lean=0.06, step=100.0, ends=(s % 2 == 0, s % 2 == 0))
            if far:
                continue
            edge = {0: ((-a, a), (a, a)), 1: ((a, a), (a, -a)), 2: ((a, -a), (-a, -a)), 3: ((-a, -a), (-a, a))}[s]
            lean = 0.06 * TIER_H
            pull = lambda e: (e[0] - out[0] * lean * 0.6, e[1] - out[1] * lean * 0.6)
            if s == 0:
                # Clear of the stair.
                fringe(m, rng, pull((-a, a)), pull((-STAIR_HALF - 1.6, a)), out, y1 - 0.05, share=0.42)
                fringe(m, rng, pull((STAIR_HALF + 1.6, a)), pull((a, a)), out, y1 - 0.05, share=0.42)
            else:
                fringe(m, rng, pull(edge[0]), pull(edge[1]), out, y1 - 0.05, share=0.48)
    # The stair, worn in its middle, and its two balustrades with a block at the foot.
    steps = 36
    rise = PYRAMID_TOP / steps
    if far:
        poly(m, [(-STAIR_HALF, 0.0, STAIR_FOOT), (STAIR_HALF, 0.0, STAIR_FOOT), (STAIR_HALF, PYRAMID_TOP + 0.3, stair_z(PYRAMID_TOP)), (-STAIR_HALF, PYRAMID_TOP + 0.3, stair_z(PYRAMID_TOP))], TP, (0, 1, 1))
    for i in range(0 if far else steps):
        y = rise * i
        za, zb = stair_z(y), stair_z(y + rise)
        poly(m, [(-STAIR_HALF, y - 0.05, za), (STAIR_HALF, y - 0.05, za), (STAIR_HALF, y + rise, za), (-STAIR_HALF, y + rise, za)], TP, (0, 0, 1))
        poly(m, [(-STAIR_HALF, y + rise, za), (STAIR_HALF, y + rise, za), (STAIR_HALF, y + rise, zb), (-STAIR_HALF, y + rise, zb)], TP, UP)
    for s in (-1, 1):
        x0, x1 = sorted((s * STAIR_HALF, s * (STAIR_HALF + 1.5)))
        prof = [(stair_z(-0.5), -FOOT), (stair_z(-0.5), 0.9), (stair_z(PYRAMID_TOP), PYRAMID_TOP + 0.9), (8.0, PYRAMID_TOP + 0.9), (8.0, PYRAMID_TOP - 0.4)]
        S.xprism(m, prof, x0, x1, TS)
        for x, o in ((x0, -1), (x1, 1)):
            poly(m, [(x, yy, zz) for zz, yy in prof], TS, (o, 0, 0))
        box(m, x0 - 0.35, x1 + 0.35, -FOOT, 2.6, STAIR_FOOT - 0.6, STAIR_FOOT + 1.9, TP)
        if not far:
            # The foot's block is a beast's head: a jaw, a snout and two eyes.
            c = (x0 + x1) / 2
            obox(m, (c, 0.5, STAIR_FOOT + 1.9), (0, 0, 1), -0.75, 0.75, 0.0, 0.35, 0.0, 0.9, TP)
            obox(m, (c, 1.2, STAIR_FOOT + 1.9), (0, 0, 1), -0.75, 0.75, 0.0, 0.75, 0.0, 1.1, TP)
            for u in (-0.6, 0.6):
                obox(m, (c + u, 2.1, STAIR_FOOT + 1.9), (0, 0, 1), -0.2, 0.2, -0.2, 0.25, 0.0, 0.15, HO)
    if not far:
        for _ in range(9):
            y = rise * int(rng.integers(3, steps - 3))
            x = rng.uniform(-STAIR_HALF + 0.8, STAIR_HALF - 0.8)
            poly(m, [(x + 0.9 * math.cos(b), y + rise + 0.02, stair_z(y) - 0.32 + 0.3 * math.sin(b)) for b in np.linspace(0, 2 * math.pi, 7)[:-1]], MO, UP)
    # The fallen corner: a cone of rubble over the tiers, grown over in broad patches.
    cx, cz, _, r = SLUMP
    sides, rings = (16, 4) if far else (36, 11)
    wear = seeded("temple_pyramid_slump")
    grid = []
    for j in range(rings + 1):
        rr = 1.25 * r * j / rings
        row = []
        for i in range(sides):
            a = 2 * math.pi * (i + (0.5 if j % 2 else 0.0)) / sides
            x, z = cx + rr * math.cos(a), cz + rr * math.sin(a)
            y = slump_at(x, z)
            row.append(V((x, max(y + (0.0 if far or y < 0.0 else wear.uniform(-0.55, 0.75)), -0.5), z)))
        grid.append(row)

    def solid(p):
        # The tiers' height under a point.
        a = max(abs(p[0]), abs(p[2]))
        return max([TIER_H * (k + 1) for k, e in enumerate(TIERS) if a < e - 1.6], default=0.0)

    for j in range(rings):
        for i in range(sides):
            v = (i + 1) % sides
            # Every other ring is turned half a step, so the triangles lean the other way there.
            tris = ((grid[j][i], grid[j][v], grid[j + 1][i]), (grid[j + 1][i], grid[j + 1][v], grid[j][v])) if j % 2 == 0 else ((grid[j][i], grid[j][v], grid[j + 1][v]), (grid[j + 1][i], grid[j + 1][v], grid[j][i]))
            for tri in tris:
                if np.linalg.norm(np.cross(tri[1] - tri[0], tri[2] - tri[0])) < 1e-3 or all(solid(p) > p[1] + 1.0 or p[1] < -0.45 for p in tri):
                    continue
                c = sum(tri) / 3
                green = math.sin(0.33 * c[0] + 1.1) + math.sin(0.41 * c[2] + 0.4) + 0.6 * math.sin(0.27 * (c[0] - c[2]))
                poly(m, list(tri), SO if green > 0.75 else CR if green > 0.45 else RB, UP)
    if not far:
        for _ in range(110):
            a, rr = rng.uniform(0, 2 * math.pi), r * math.sqrt(rng.uniform(0.01, 1.3))
            x, z = cx + rr * math.cos(a), cz + rr * math.sin(a)
            y = max(slump_at(x, z), 0.0)
            if solid((x, 0, z)) < y + 0.5:
                blocks(m, rng, (TS, TP, TD)[int(rng.integers(3))], (x, x, z, z), 1, (0.9, 2.8), y=y - 0.2, tilt=34)


def temple_pyramid():
    """The temple's stepped pyramid, 60 m square and 22 m to its top: six worn tiers under creepers, a stair up the front,
    a shrine on it, and the back right corner fallen in a cone of rubble. It stands and never dies."""
    rng = seeded("temple_pyramid")
    md = Model()
    pyramid_body(md.near, rng)
    pyramid_body(md.far, rng, far=True)
    pyramid_shrine(md.near, rng)
    pyramid_shrine(md.far, rng, far=True)
    for i, a in enumerate(TIERS):
        md.cols.append(S.col_frustum_rect(a, a, a - 0.2, a - 0.2, -FOOT if i == 0 else TIER_H * i - 0.2, TIER_H * (i + 1) - 0.1))
    y = PYRAMID_TOP
    md.cols += [S.col_xprism([(STAIR_FOOT + 0.5, -FOOT), (STAIR_FOOT + 0.5, 0.9), (STAIR_FOOT - STAIR_RUN * y, y + 0.9), (0.0, y), (0.0, -FOOT)], -STAIR_HALF - 1.5, STAIR_HALF + 1.5),
                col_box(-8.6, 8.6, y - 0.4, y + 0.9, -7.9, 4.9), col_box(-7.4, 2.0, y + 0.9, y + 7.4, -6.7, 3.7), col_box(2.0, 7.4, y + 0.9, y + 4.2, 2.3, 3.7), col_box(2.0, 7.4, y + 0.9, y + 3.6, -6.7, -5.3),
                col_box(-5.0, -1.0, y + 8.5, y + 12.9, -2.1, -0.9), col_cyl(SLUMP[0], SLUMP[1], SLUMP[3], 0.0, 0.5, 12, cone=0.8 * SLUMP[2])]
    return md


def temple_causeway():
    """A bay of the temple's paved way, 16 m by 10: slabs heaved and gapped, a kerb of long stones either side."""
    rng = seeded("temple_causeway")
    md = Model()
    n = md.near
    h, w = BAY / 2, 5.0
    # It runs along Z, so its bays follow one another toward the pyramid.
    for zs in np.arange(-h, h, 2.0):
        x = -w + 0.9
        while x < w - 1.0:
            deep = min(rng.uniform(1.4, 2.8), w - 0.9 - x)
            if deep < 0.6:
                break
            lift = rng.uniform(0.12, 0.3)
            if rng.uniform() < 0.86:
                box(n, x + 0.04, x + deep - 0.04, -0.4, lift, zs + 0.04, zs + 1.96, PV if rng.uniform() < 0.7 else TP)
            x += deep
        for s in (-1, 1):
            if rng.uniform() < 0.9:
                box(n, *sorted((s * (w - 0.85), s * w)), -0.5, rng.uniform(0.4, 0.62), zs + 0.05, zs + 1.95, TS)
    poly(n, [(-w + 0.8, 0.07, -h), (w - 0.8, 0.07, -h), (w - 0.8, 0.07, h), (-w + 0.8, 0.07, h)], MO, UP)
    growth(n, rng, (-w + 1.2, w - 1.2, -h + 1.2, h - 1.2), 0.32, 7, (0.5, 1.3))
    f = md.far
    poly(f, [(-w, 0.25, -h), (w, 0.25, -h), (w, 0.25, h), (-w, 0.25, h)], PV, UP)
    for s in (-1, 1):
        box(f, *sorted((s * (w - 0.85), s * w)), 0.0, 0.5, -h, h, TS)
    md.cols.append(col_box(-w, w, -0.5, 0.25, -h, h))
    return md


GATE_HALF, GATE_T = 15.0, 6.0


def temple_gate():
    """The temple's gate, 30 m wide and 19 high: two massive piers and a corbelled passage 14 m wide between them, its crest
    broken over the right pier."""
    rng = seeded("temple_gate")
    md = Model()
    way = [corbel(8.0, 22.0, -0.02, 7.0, 6.0)]
    tops = [(0, 11.2), (3.2, 11.2), (3.22, 14.2), (7.4, 14.2), (7.42, 16.6), (17.4, 16.6), (18.0, 15.8), (20.4, 15.4), (21.6, 14.2), (23.4, 13.0), (25.6, 10.6), (27.4, 9.6), (30.0, 8.9)]
    for m, r in ((md.near, rng), (md.far, None)):
        wall(m, (-GATE_HALF, 0.0), (GATE_HALF, 0.0), GATE_T, tops, STONE, way, r, foot=-FOOT, cap=0.2, lean=0.04, step=100.0)
        # The crest: a pierced comb over the passage.
        wall(m, (-7.0, 0.0), (1.6, 0.0), 1.4, [(0, 18.6), (2.0, 19.8), (5.6, 19.8), (6.4, 18.9), (8.6, 17.4)], (TP, TP, TD), [lintel(1.4, 2.2, 17.4, 18.7), lintel(3.4, 4.2, 17.4, 18.9), lintel(5.4, 6.2, 17.4, 18.3)], r, foot=16.4, cap=0.1)
        for s in (-1, 1):
            # Each pier steps out at its foot.
            box(m, *sorted((s * 7.4, s * 15.6)), -FOOT, 1.2, -3.7, 3.7, TP)
    n = md.near
    for s in (1, -1):
        face = s * (GATE_T / 2)
        for y, x1 in ((6.6, 15.0), (10.4, 9.4)):
            for a, b in ((-15.1, -7.05), (7.05, x1)):
                z0, z1 = sorted((face - s * (0.04 * y + 0.4), face - s * 0.04 * y + s * 0.4))
                box(n, a, b, y, y + 0.55, z0, z1, TP, bottom=True)
        # A great mask on each pier: brow, eyes, nose and mouth.
        for x in (-11.2, 11.2):
            z = face - s * 0.12
            obox(n, (x, 5.0, z), (0, 0, s), -1.9, 1.9, 0.0, 0.6, 0.0, 0.7, TP)
            obox(n, (x, 3.2, z), (0, 0, s), -0.4, 0.4, 0.0, 1.8, 0.0, 0.8, TP)
            obox(n, (x, 1.9, z), (0, 0, s), -1.3, 1.3, 0.0, 0.8, 0.0, 0.5, TP)
            face_on(n, (x, 2.3, z), (0, 0, s), -1.0, 1.0, -0.18, 0.18, HO, lift=0.52)
            for u in (-1.15, 1.15):
                obox(n, (x + u, 4.35, z), (0, 0, s), -0.6, 0.6, -0.45, 0.45, 0.0, 0.3, TP)
                face_on(n, (x + u, 4.35, z), (0, 0, s), -0.36, 0.36, -0.28, 0.28, HO, lift=0.32)
        fringe(n, rng, (-15.0 if s > 0 else -4.0, face - s * 0.45), (-11.9 if s > 0 else -11.7, face - s * 0.45), (0, s), 11.2, drop=(1.0, 3.6), share=0.7)
        fringe(n, rng, (-7.4, face - s * 0.62), (3.0, face - s * 0.62), (0, s), 16.5, drop=(0.8, 3.0), share=0.55)
    blocks(n, rng, TP, (11.0, 18.0, 3.6, 8.0), 9, (0.9, 2.2), tilt=26)
    blocks(n, rng, TS, (10.0, 18.0, -7.5, -3.6), 7, (0.9, 2.2), tilt=26)
    heaps(n, rng, RB, (13.0, 17.0, -4.0, 5.0), 4, (1.6, 2.8), (0.6, 1.6))
    md.cols += [col_box(-15.2, -7.0, -FOOT, 13.8, -3.0, 3.0), col_box(7.0, 15.2, -FOOT, 10.6, -3.0, 3.0), col_box(-7.0, 7.0, 13.0, 16.4, -2.6, 2.6),
                col_box(-7.0, -4.6, 9.0, 13.0, -2.8, 2.8), col_box(4.6, 7.0, 9.0, 13.0, -2.8, 2.8), col_box(-7.0, 1.0, 16.4, 19.6, -0.7, 0.7)]
    rw = seeded("temple_gate_wreck")
    for m, r in ((md.wreck, rw), (md.wreck_far, None)):
        for s in (-1, 1):
            x0, x1 = sorted((s * 7.0, s * 15.0))
            ringed(m, (x0 + x1) / 2, 0.0, 4.0, 1.6, [worn_top(rw, 8.0, 5.2, 1.4, 1.8), worn_top(rw, 4.8, 4.6, 1.2, 1.8), worn_top(rw, 8.0, 5.2, 1.4, 1.8), worn_top(rw, 4.8, 4.6, 1.2, 1.8)], STONE, ([], [], [], []), r, 0.0)
            A.heap(m, RB, s * 11.0, 0.0, 5.6, 4.2, rw, n=11)
        A.heap(m, RB, 0.0, 0.3, 5.4, 1.8, rw, n=11)
    blocks(md.wreck, rw, TS, (-15.0, 15.0, -8.0, 8.0), 34, (0.9, 2.8), tilt=34)
    blocks(md.wreck, rw, TP, (-9.0, 9.0, -6.0, 6.0), 14, (0.9, 2.4), y=0.9, tilt=34)
    md.debris += stones(rw, (-12, 12, -4, 4), TS, 6, (1.0, 2.0)) + stones(rw, (-12, 12, -4, 4), TP, 5, (0.8, 1.6))
    md.wreck_cols += [col_box(-15.0, -7.0, 0.0, 3.2, -4.0, 4.0), col_box(7.0, 15.0, 0.0, 3.2, -4.0, 4.0), col_box(-7.0, 7.0, 0.0, 1.2, -4.0, 4.0)]
    return md


def idol_figure(m, far=False):
    """A squat stone figure: legs, a belly with the hands folded on it, and a great head under a topknot."""
    S.frustum_rect(m, 1.5, 1.2, 1.7, 1.35, 1.2, 4.6, TS, top=MO)
    box(m, -1.45, 1.45, 4.6, 7.4, -1.25, 1.2, TS, bottom=True)
    A.frustum(m, 0, 0, 1.15, 0.85, 7.4, 8.6, 8, TP, top=MO)
    if far:
        return
    for s in (-1, 1):
        obox(m, (s * 1.62, 1.6, 0.1), (0, 0, 1), -0.32, 0.32, 0.6, 2.9, -0.5, 0.5, TS)
        obox(m, (s * 0.8, 2.3, 1.22), (0, 0, 1), -0.85, 0.75, 0.0, 0.5, 0.0, 0.42, TS)
        obox(m, (s * 0.85, 1.2, 1.2), (0, 0, 1), -0.5, 0.5, 0.0, 0.85, 0.0, 0.5, TS)
        # The ears, the eyes and the long lids over them.
        obox(m, (s * 1.45, 5.0, 0.0), (s, 0, 0), -0.4, 0.4, 0.0, 1.7, 0.0, 0.28, TS)
        face_on(m, (s * 0.68, 6.2, 1.2), (0, 0, 1), -0.42, 0.42, -0.26, 0.26, HO, lift=0.02)
        obox(m, (s * 0.68, 5.88, 1.2), (0, 0, 1), -0.5, 0.5, 0.0, 0.1, 0.0, 0.16, TP)
    obox(m, (0, 6.5, 1.2), (0, 0, 1), -1.4, 1.4, 0.0, 0.5, 0.0, 0.42, TP)
    obox(m, (0, 5.35, 1.2), (0, 0, 1), -0.3, 0.3, 0.0, 1.25, 0.0, 0.52, TP)
    obox(m, (0, 4.78, 1.2), (0, 0, 1), -0.8, 0.8, 0.0, 0.38, 0.0, 0.26, TP)
    face_on(m, (0, 4.97, 1.46), (0, 0, 1), -0.62, 0.62, -0.05, 0.05, HO, lift=0.01)
    box(m, -1.62, 1.62, 7.1, 7.45, -1.4, 1.36, TP, bottom=True)


def temple_idol():
    """An idol of the temple's way, 8.6 m tall on its plinth, moss on its shoulders."""
    rng = seeded("temple_idol")
    md = Model()
    for m in (md.near, md.far):
        box(m, -2.3, 2.3, -FOOT, 0.7, -2.1, 2.1, TP)
        box(m, -1.95, 1.95, 0.7, 1.2, -1.75, 1.75, TS)
        idol_figure(m, far=m is md.far)
    n = md.near
    for x0, x1, z0, z1, y in ((-2.2, 2.2, 1.4, 2.0, 0.72), (-1.9, 1.9, -1.7, -1.3, 1.22)):
        growth(n, rng, (x0, x1, z0, z1), y, 4, (0.3, 0.7))
    fringe(n, rng, (-1.62, 1.36), (1.62, 1.36), (0, 1), 7.42, MO, (0.05, 0.4), 1.0, 0.3)
    fringe(n, rng, (1.62, -1.4), (-1.62, -1.4), (0, -1), 7.42, CR, (0.6, 3.0), 1.0, 0.3)
    blocks(n, rng, TP, (2.2, 3.4, -1.5, 2.6), 3, (0.4, 0.9))
    md.cols += [col_box(-2.3, 2.3, -FOOT, 1.2, -2.1, 2.1), col_box(-1.7, 1.7, 1.2, 8.4, -1.35, 1.5)]
    for m in (md.wreck, md.wreck_far):
        box(m, -2.3, 2.3, -0.4, 0.7, -2.1, 2.1, TP)
        A.heap(m, RB, 0.0, 0.0, 1.9, 2.4, rng, n=9, y=0.6)
        # The head lies on its cheek before the plinth.
        whole = Mesh()
        idol_figure(whole, far=m is md.wreck_far)
        head = Mesh()
        head.faces = [f for f in whole.faces if min(p[1] for p in f[0]) > 4.55]
        put(m, A.lay(head, rot(ry=24, rz=78), (3.6, 0, 3.0), sink=0.5))
    blocks(md.wreck, rng, TS, (-3.8, 4.0, -3.4, 4.0), 12, (0.6, 1.7), tilt=32)
    md.debris += stones(rng, (-2, 2, -2, 2), TS, 5, (0.6, 1.3))
    md.wreck_cols.append(col_box(-2.3, 2.3, 0.0, 1.6, -2.1, 2.1))
    return md


def temple_shrine():
    """A side shrine, 14 m square: two worn platforms, a short stair and a cella with four pillars before it, roofless."""
    rng = seeded("temple_shrine")
    md = Model()
    for m, r in ((md.near, rng), (md.far, None)):
        for i, (a, y0, y1) in enumerate(((7.0, -FOOT, 1.6), (5.6, 1.6, 3.0))):
            for p, q in (((-a, a - 0.6), (a, a - 0.6)), ((a - 0.6, a - 1.2), (a - 0.6, -a + 1.2)), ((a, -a + 0.6), (-a, -a + 0.6)), ((-a + 0.6, -a + 1.2), (-a + 0.6, a - 1.2))):
                length = abs(q[0] - p[0]) + abs(q[1] - p[1])
                wear = seeded("temple_shrine_%d_%.1f_%.1f" % (i, *p))
                wall(m, p, q, 1.2, worn_top(wear, length, y1, y1 - 0.55, 2.6), STONE, (), r, foot=y0 if i == 0 else y0 - 0.4, cap=0.08, step=100.0)
            box(m, -a + 1.15, a - 1.15, y0, y1 - 0.12, -a + 1.15, a - 1.15, PV)
        f = 2.9
        wall(m, (3.6, -3.9), (-3.6, -3.9), 1.0, [(0, f + 2.6), (2, f + 3.7), (5, f + 4.4), (7.2, f + 4.4)], STONE, (), r, foot=f, cap=0.08)
        wall(m, (-3.1, -3.4), (-3.1, 1.2), 1.0, [(0, f + 4.4), (3, f + 4.2), (4.6, f + 3.2)], STONE, (), r, foot=f, cap=0.08)
        wall(m, (3.1, 1.2), (3.1, -3.4), 1.0, [(0, f + 0.8), (2, f + 1.6), (4.6, f + 2.6)], STONE, (), r, foot=f, cap=0.08)
        wall(m, (-3.6, 0.7), (3.6, 0.7), 1.0, [(0, f + 3.2), (2.4, f + 3.9), (4.6, f + 3.9), (5.4, f + 2.0), (7.2, f + 0.8)], STONE, [lintel(2.8, 4.4, f - 0.02, f + 2.9)], r, foot=f, cap=0.08)
        for x, h in ((-3.0, 3.4), (-1.1, 3.4), (1.1, 1.5), (3.0, 2.6)):
            A.frustum(m, x, 3.6, 0.48, 0.42, f - 0.05, f + h, 8, TP, top=TP)
        box(m, -3.7, -0.4, f + 3.4, f + 3.95, 3.1, 4.1, TS, bottom=True)
        K.stairs(m, (0.0, -0.1, 5.5), (0, 0, 1), 3.6, 3.0, 7, TP, run=0.55)
    n = md.near
    for a, y in ((7.0, 1.6), (5.6, 3.0)):
        fringe(n, rng, (-a, a - 0.05), (-2.2, a - 0.05), (0, 1), y - 0.2, drop=(0.3, 1.2), share=0.5)
        fringe(n, rng, (a - 0.05, a), (a - 0.05, -a), (1, 0), y - 0.2, drop=(0.3, 1.2), share=0.5)
        fringe(n, rng, (a, -a + 0.05), (-a, -a + 0.05), (0, -1), y - 0.2, drop=(0.3, 1.2), share=0.5)
    growth(n, rng, (-5.0, 5.0, 3.0, 5.0), 2.92, 5, (0.5, 1.1))
    growth(n, rng, (-2.4, 2.4, -3.2, 0.0), 2.92, 4, (0.6, 1.2))
    blocks(n, rng, TP, (4.0, 9.0, -5.0, 6.0), 8, (0.6, 1.5), tilt=24)
    blocks(n, rng, TP, (0.4, 3.2, 1.6, 4.8), 4, (0.5, 1.1), y=2.9, tilt=24)
    md.cols += [col_box(-7.0, 7.0, -FOOT, 1.5, -7.0, 7.0), col_box(-5.6, 5.6, 1.5, 2.9, -5.6, 5.6), col_box(-3.6, 0.8, 2.9, 6.8, -4.4, 1.2), col_box(0.8, 3.6, 2.9, 5.0, -4.4, 1.2), col_box(-3.6, -0.5, 2.9, 6.8, 3.1, 4.1)]
    rw = seeded("temple_shrine_wreck")
    for m, r in ((md.wreck, rw), (md.wreck_far, None)):
        ringed(m, 0.0, 0.0, 7.0, 1.2, [worn_top(rw, 14.0, 1.5, 0.3), worn_top(rw, 11.6, 1.5, 0.3), worn_top(rw, 14.0, 1.5, 0.3), worn_top(rw, 11.6, 1.5, 0.3)], STONE, ([], [], [], []), r, 0.0)
        A.heap(m, RB, 0.0, -0.6, 6.4, 3.0, rw, n=13)
    blocks(md.wreck, rw, TS, (-7.5, 7.5, -7.5, 7.5), 26, (0.7, 2.0), y=0.5, tilt=32)
    md.debris += stones(rw, (-5, 5, -5, 5), TS, 5, (0.7, 1.5)) + stones(rw, (-5, 5, -5, 5), TP, 3, (0.6, 1.2))
    md.wreck_cols.append(col_box(-6.5, 6.5, 0.0, 1.6, -6.5, 6.5))
    return md


def temple_wall():
    """A bay of the temple's wall, 16 m of great fitted stones between one and three metres high under creepers."""
    rng, md, h, t = seeded("temple_wall"), Model(), BAY / 2, 1.8
    tops = bay_top(rng, 3.2, 1.2)
    for m, r in ((md.near, rng), (md.far, None)):
        wall(m, (-h, 0.0), (h, 0.0), t, tops, (TS, TS, TP), (), r, foot=-FOOT, cap=0.12, lean=0.05)
    n = md.near
    for s in (1, -1):
        fringe(n, rng, (-s * h, s * 0.85), (s * h, s * 0.85), (0, s), 1.5, drop=(0.4, 1.4), share=0.4)
        blocks(n, rng, TP, (-h + 1, h - 1, *sorted((s * 1.3, s * 2.4))), 4, (0.6, 1.4), tilt=22)
    md.cols.append(col_box(-h, h, -FOOT, 2.1, -t / 2, t / 2))
    rw = seeded("temple_wall_wreck")
    for m, r in ((md.wreck, rw), (md.wreck_far, None)):
        wall(m, (-h, 0.0), (h, 0.0), t, worn_top(rw, BAY, 1.3, 0.2, 1.8), (TS, TS, TP), (), r, cap=0.1)
    blocks(md.wreck, rw, TS, (-h + 1, h - 1, -3.0, 3.0), 18, (0.7, 1.9), tilt=32)
    heaps(md.wreck, rw, RB, (-h + 1.5, h - 1.5, -1.2, 1.2), 5, (1.0, 1.8), (0.4, 0.9))
    md.debris += stones(rw, (-6, 6, -1, 1), TS, 5, (0.7, 1.4))
    md.wreck_cols.append(col_box(-h, h, 0.0, 0.9, -t / 2, t / 2))
    return md


S.LANDMARKS = [("temple_pyramid", temple_pyramid, "Temple pyramid, 60 m", "temple"), ("temple_causeway", temple_causeway, "Temple way, 16 m bay", "temple")]
S.KIT_ATLAS = {"temple": 2048}
S.LIT = ()
S.WORKS = [
    ("mission_church", mission_church, "Mission church, 53 m", 2048, 1024),
    ("mission_arcade", mission_arcade, "Mission arcade, 16 m bay", 1024, 512),
    ("mission_cells", mission_cells, "Mission cells, fallen, 16 m bay", 1024, 512),
    ("mission_wall", mission_wall, "Mission corral wall, 16 m bay", 512, 256),
    ("mission_well", mission_well, "Mission well", 512, 256),
    ("mission_cross", mission_cross, "Mission cross", 256, 256),
    ("temple_gate", temple_gate, "Temple gate, 30 m", 1024, 512),
    ("temple_idol", temple_idol, "Temple idol, 8.6 m", 512, 256),
    ("temple_shrine", temple_shrine, "Temple side shrine", 1024, 512),
    ("temple_wall", temple_wall, "Temple wall, 16 m bay", 1024, 512),
]

if __name__ == "__main__":
    S.main()
