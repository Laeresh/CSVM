"""The generated airfield's own model, 1930s: the control tower. A brick shaft on a concrete plinth with the
hangars' yellow and brown checks round its head and on its roof, a walkway with a pipe rail, an eight-sided
glazed cab, and on the cab's roof a mast with a windsock and a red obstruction light. A one-storey office
stands against the shaft, and an iron stair climbs its outside to a door under the walkway. The front (+Z)
faces the runway.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species airfield, its lines
starting COAL_TOWN: the bake, the export, the lit windows (-Panes) and the render cells are coal_town.py's,
on this module's table. The node contract is there too.
"""

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import coal_town as A  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import (V, Mesh, Model, beam, box, col_box, col_cyl, cylinder, door, obox, poly, put,  # noqa: E402
                       railing, rot, slab, window)

UP = K.UP
# The checks are the paints of C1's hangar roofs, which stand beside it.
A.MATS = A.MATS + [
    ("airfield_brick", "red_brick", 1.4, (1.02, 0.74, 0.56), None, 0.0),
    ("render_cream", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.80, 0.77, 0.68), 0.85),
    ("check_yellow", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.78, 0.58, 0.24), 0.9),
    ("check_brown", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.29, 0.17, 0.09), 0.9),
    ("rail_white", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.78, 0.78, 0.74), 0.9),
    ("sock_orange", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.80, 0.32, 0.10), 0.95),
    ("red_glass", None, 1.0, (0.36, 0.02, 0.015), None, 0.0),
]
A.M = M = {name: i for i, (name, *_) in enumerate(A.MATS)}
CH, GL, ST, BK = M["char"], M["glass"], M["steel"], M["black"]
BRK, CO, CR = M["airfield_brick"], M["concrete"], M["render_cream"]
WH, RW = M["trim_white"], M["rail_white"]
K.configure([t for _, _, t, *_ in A.MATS], CH)

# The shaft's half width, the walkway's height and half width, the cab's roof and the obstruction light's middle.
# GeneratedModels.Specs repeats LIGHT_Y as the lit glass.
S, DECK, D, ROOF, LIGHT_Y = 2.8, 11.6, 4.3, 15.0, 20.2
# The foot of the band of checks round the shaft, under the walkway's brackets.
BAND = 8.55
# The cab: an octagon, its flats this far from the middle.
CAB = 2.75
# The office on the shaft's +X side: x from S, and its z and height.
OX, OZ0, OZ1, OH = 7.4, -2.5, 2.3, 3.5


def checks(m, half, y0, y1, cols, rows):
    """A band of yellow and brown squares round a square block's four faces."""
    w, h = 2 * half / cols, (y1 - y0) / rows
    for f, (out, c) in enumerate((((0, 0, 1), (0, 0, half)), ((1, 0, 0), (half, 0, 0)), ((0, 0, -1), (0, 0, -half)), ((-1, 0, 0), (-half, 0, 0)))):
        for i in range(cols):
            for j in range(rows):
                K.face_on(m, c, out, -half + i * w, -half + (i + 1) * w, y0 + j * h, y0 + (j + 1) * h,
                          M["check_yellow"] if (i + j + f * cols) % 2 else M["check_brown"], lift=0.0)


def octagon(r, y):
    """The corners of an octagon whose flats stand r from the middle, a flat facing +Z."""
    c = r / math.cos(math.pi / 8)
    return [V((c * math.cos(math.pi / 8 + k * math.pi / 4), y, c * math.sin(math.pi / 8 + k * math.pi / 4))) for k in range(8)]


def ring(m, r0, y0, r1, y1, k):
    """The eight faces between two octagons."""
    a, b = octagon(r0, y0), octagon(r1, y1)
    for i in range(8):
        j = (i + 1) % 8
        mid = a[i] + a[j]
        poly(m, [a[i], a[j], b[j], b[i]], k, (mid[0], r0 - r1, mid[2]))


def check_roof(m, r, y, cell=1.75):
    """The cab's flat roof in checks as the hangars' roofs are: each square of a grid cut to the octagon r wide."""
    edges = [(math.cos(k * math.pi / 4), math.sin(k * math.pi / 4)) for k in range(8)]
    for i in range(-3, 3):
        for j in range(-3, 3):
            pts = [(i * cell, j * cell), ((i + 1) * cell, j * cell), ((i + 1) * cell, (j + 1) * cell), (i * cell, (j + 1) * cell)]
            for ex, ez in edges:
                kept = []
                for (ax, az), (bx, bz) in zip(pts, pts[1:] + pts[:1]):
                    a, b = r - ax * ex - az * ez, r - bx * ex - bz * ez
                    if a >= 0:
                        kept.append((ax, az))
                    if a * b < 0:
                        kept.append((ax + (bx - ax) * a / (a - b), az + (bz - az) * a / (a - b)))
                pts = kept
            if len(pts) > 2:
                poly(m, [(x, y, z) for x, z in pts], M["check_yellow"] if (i + j) % 2 else M["check_brown"], UP)


def cab(m, y=DECK):
    """The glazed cab standing on y: a cream dado, a window in each of its eight sides, and the roof slab over its eaves."""
    sill, head, roof = y + 0.85, y + 2.85, y + ROOF - DECK
    ring(m, CAB, y, CAB, sill, CR)
    ring(m, CAB, sill, CAB, head + 0.2, WH)
    for k in range(8):
        a = k * math.pi / 4
        out = (math.sin(a), 0, math.cos(a))
        window(m, (CAB * out[0], (sill + head) / 2, CAB * out[2]), out, 1.96, head - sill - 0.1, WH, GL, panes=(2, 1), t=0.09)
    ring(m, CAB, head + 0.2, CAB + 0.75, head + 0.2, CR)
    ring(m, CAB + 0.75, head + 0.2, CAB + 0.75, roof, CR)
    check_roof(m, CAB + 0.75, roof)


def mast(m, y=ROOF):
    """The mast on the roof: a tapered pole, its windsock streaming to +X, and the red lamp on its top."""
    x, z, top = 0.0, -0.9, y + LIGHT_Y - ROOF
    A.frustum(m, x, z, 0.28, 0.2, y, y + 0.35, 8, ST, top=ST)
    A.frustum(m, x, z, 0.09, 0.06, y + 0.35, top - 0.2, 6, RW)
    cylinder(m, x, z, 0.2, top - 0.26, top - 0.17, 8, ST, top=ST, bottom=ST)
    cylinder(m, x, z, 0.15, top - 0.17, top + 0.15, 8, M["red_glass"])
    cylinder(m, x, z, 0.19, top + 0.15, top + 0.2, 8, ST, top=ST, cone=0.12, bottom=ST)
    sock = Mesh()
    r = np.linspace(0.42, 0.2, 6)
    for i in range(5):
        A.frustum(sock, 0, 0, r[i], r[i + 1], i * 0.55, (i + 1) * 0.55, 8, M["sock_orange"] if i % 2 == 0 else WH)
    for y0, rr, out in ((0.0, r[0], -UP), (2.75, r[5], UP)):
        poly(sock, [(rr * math.cos(k * math.pi / 4), y0, rr * math.sin(k * math.pi / 4)) for k in range(8)], BK, out)
    arm = top - 0.9
    beam(m, (x, arm, z), (x + 0.5, arm, z), ST, 0.06)
    put(m, sock, rot(rz=-104), (x + 0.5, arm, z))


def flight(m, foot, head, across, n):
    """An iron stair from foot to head, 1.1 m wide toward across: two stringers, n treads, and a pipe rail on its far side."""
    p, q, a = V(foot), V(head), V(across)
    for s in (0.05, 1.05):
        beam(m, p + a * s, q + a * s, ST, 0.14)
    for i in range(1, n):
        c = p + (q - p) * i / n
        beam(m, c + a * 0.05 + UP * 0.08, c + a * 1.05 + UP * 0.08, ST, 0.2)
    for s in (0.55, 1.05):
        beam(m, p + a * 1.05 + UP * s, q + a * 1.05 + UP * s, RW, 0.06)
    for i in range(5):
        c = p + a * 1.05 + (q - p) * i / 4
        beam(m, c, c + UP * 1.05, RW, 0.06)


def pipe_rail(m, p, q):
    """The walkway's rail: three pipes and a post every 1.4 m."""
    p, q = V(p), V(q)
    for h in (0.4, 0.75, 1.1):
        beam(m, p + UP * h, q + UP * h, RW, 0.07)
    n = max(1, round(float(np.linalg.norm(q - p)) / 1.4))
    for i in range(n):
        c = p + (q - p) * i / n
        beam(m, c, c + UP * 1.1, RW, 0.08)


def deck_slab(m, y0, y1):
    box(m, -D, D, y0, y1, -D, D, CO, bottom=True)


def control_tower():
    """The tower: the shaft 5.6 m across, the walkway 11.6 m up, the cab's roof at 15 m and the light at 20 m."""
    rng = A.seeded("control_tower")
    md = Model()
    n = md.near
    head = DECK - 0.35
    # The shaft: a plinth, brick to the check band, cream string courses, and a pilaster up each corner.
    box(n, -S - 0.12, S + 0.12, 0, 0.55, -S - 0.12, S + 0.12, CO)
    box(n, -S, S, 0.55, BAND, -S, S, BRK, top=False)
    box(n, -S, S, BAND + 1.4, head, -S, S, BRK, top=False)
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * (S - 0.3), sz * (S - 0.3)
            box(n, x - 0.4, x + 0.4, 0.55, BAND - 0.1, z - 0.4, z + 0.4, BRK, top=False)
    checks(n, S, BAND, BAND + 1.4, 8, 2)
    for y0, y1, o in ((BAND + 1.4, BAND + 1.55, 0.14), (BAND - 0.2, BAND, 0.2), (4.05, 4.25, 0.14)):
        box(n, -S - o, S + o, y0, y1, -S - o, S + o, CR, bottom=True)
    # The front: the door under a hood, a tall stair window and a pair of office lights beside it.
    door(n, (0, 0.55, S), (0, 0, 1), 1.3, 2.4, M["door_green"], WH)
    box(n, -1.1, 1.1, 0, 0.36, S, S + 1.1, CO)
    box(n, -1.2, 1.2, 3.2, 3.36, S, S + 1.0, CR, bottom=True)
    window(n, (0, 6.3, S), (0, 0, 1), 1.3, 3.4, WH, GL, panes=(2, 4))
    for y in (2.3, 6.3):
        window(n, (0, y, -S), (0, 0, -1), 1.1, 1.7, WH, GL)
    window(n, (S, 6.3, 0), (1, 0, 0), 1.1, 1.7, WH, GL)
    window(n, (-S, 6.3, 0.9), (-1, 0, 0), 1.1, 1.7, WH, GL)
    # The walkway on its brackets, the rail round it and the cab in its middle.
    deck_slab(n, head, DECK)
    for out in ((0, 0, 1), (1, 0, 0), (0, 0, -1), (-1, 0, 0)):
        u, _, o = K.frame_of(out)
        for s in (-2.3, 0.0, 2.3):
            foot = o * S + u * s + UP * (head - 1.3)
            beam(n, foot, o * (D - 0.35) + u * s + UP * (head - 0.05), ST, 0.16)
    e = D - 0.12
    c = [(-e, DECK, e), (e, DECK, e), (e, DECK, -e), (-e, DECK, -e)]
    for i in range(4):
        pipe_rail(n, c[i], c[(i + 1) % 4])
    cab(n)
    mast(n)
    # The office against the shaft's +X side, its flat roof behind a coped parapet.
    box(n, S, OX, 0, OH, OZ0, OZ1, BRK, top=False)
    A.tub(n, S, OX, OH, OH + 0.45, OZ0, OZ1, BRK, t=0.25, floor=OH, floor_k=M["tarpaper"], rim_k=CR)
    for z, s in ((OZ1, 1), (OZ0, -1)):
        obox(n, ((S + OX) / 2, OH - 0.05, z), (0, 0, s), -(OX - S) / 2, (OX - S) / 2, 0, 0.2, 0, 0.1, CR)
    obox(n, (OX, OH - 0.05, (OZ0 + OZ1) / 2), (1, 0, 0), OZ0 - (OZ0 + OZ1) / 2 - 0.1, (OZ1 - OZ0) / 2 + 0.1, 0, 0.2, 0, 0.1, CR)
    window(n, ((S + OX) / 2 + 0.1, 1.85, OZ1), (0, 0, 1), 2.6, 1.5, WH, GL, panes=(4, 2))
    window(n, (OX, 1.85, -1.1), (1, 0, 0), 1.2, 1.5, WH, GL)
    door(n, (OX, 0.1, 1.0), (1, 0, 0), 1.0, 2.2, M["door_green"], WH)
    # The outside stair: up the apron side (-X), round the back, to the door under the walkway.
    y1, y2, L = 3.7, 6.7, 2.6
    flight(n, (-S, 0, L), (-S, y1, -L), (-1, 0, 0), 13)
    flight(n, (-L, y1, -S), (L - 1.3, y2, -S), (0, 0, -1), 13)
    for x0, x1, y in ((-S - 1.15, -L, y1), (L - 1.3, S + 0.1, y2)):
        box(n, x0, x1, y - 0.12, y, -S - 1.15, -S, ST, bottom=True)
    beam(n, (-S - 1.05, 0, -S - 1.05), (-S - 1.05, y1 + 1.05, -S - 1.05), ST, 0.12)
    beam(n, (S, 0, -S - 1.05), (S, y2 + 1.05, -S - 1.05), ST, 0.12)
    for h in (0.55, 1.05):
        beam(n, (-S - 1.05, y1 + h, -L), (-S - 1.05, y1 + h, -S - 1.05), RW, 0.06)
        beam(n, (-S - 1.05, y1 + h, -S - 1.05), (-L, y1 + h, -S - 1.05), RW, 0.06)
        beam(n, (L - 1.3, y2 + h, -S - 1.05), (S, y2 + h, -S - 1.05), RW, 0.06)
        beam(n, (S, y2 + h, -S - 1.05), (S, y2 + h, -S), RW, 0.06)
    door(n, (S - 0.95, y2, -S), (0, 0, -1), 0.95, 1.65, M["door_green"], WH)
    # Far: the same blocks with their bands, no framing.
    f = md.far
    box(f, -S, S, 0, BAND, -S, S, BRK, top=False)
    checks(f, S, BAND, BAND + 1.4, 4, 1)
    box(f, -S, S, BAND + 1.4, head, -S, S, BRK, top=False)
    deck_slab(f, head, DECK)
    ring(f, CAB, DECK, CAB, DECK + 0.85, CR)
    ring(f, CAB, DECK + 0.85, CAB, DECK + 3.0, GL)
    ring(f, CAB + 0.75, DECK + 3.0, CAB + 0.75, ROOF, CR)
    check_roof(f, CAB + 0.75, ROOF)
    box(f, S, OX, 0, OH + 0.45, OZ0, OZ1, BRK)
    box(f, -0.1, 0.1, ROOF, LIGHT_Y, -1.0, -0.8, RW)
    md.cols += [col_box(-S - 0.12, S + 0.12, 0, head, -S - 0.12, S + 0.12), col_box(-D, D, head, DECK + 1.1, -D, D),
                col_cyl(0, 0, CAB + 0.8, DECK, ROOF), col_cyl(0, -0.9, 0.2, ROOF, LIGHT_Y + 0.35),
                col_box(S, OX + 0.1, 0, OH + 0.45, OZ0 - 0.1, OZ1 + 0.1), col_box(-S - 1.15, -S, 0, y1 + 1.0, -S - 1.15, L),
                col_box(-S, S + 0.1, 0, y2 + 1.0, -S - 1.15, -S)]
    ruin(md, rng)
    return md


def ruin(md, rng):
    """The tower brought down: the shaft broken off to its corners, the office burnt out beside it, the cab fallen on
    its side toward the runway with its walkway slab and mast, brick heaped where they came down."""
    W, F = md.wreck, md.wreck_far
    rect = (-S, S, -S, S)
    A.burnt_masonry(md, rect, 7.6, BRK, CO, rng, far_h=4.6)
    for p, q, out in K.sides((S, OX, OZ0, OZ1)):
        if out[0] >= 0:
            A.broken_wall(W, p, q, out, OH, rng, BRK, t=0.25)
    A.heap(W, CH, (S + OX) / 2, 0.0, 1.5, 1.3, rng)
    slab(W, M["tarpaper"], 2.8, 3.2, rot(0, 8, -24), ((S + OX) / 2 + 0.3, 0.95, -0.4))
    fallen = Mesh()
    cab(fallen, 0.0)
    fallen = A.charred(fallen, rng, 0.4, keep=(GL,))
    put(W, A.lay(fallen, rot(rx=36, ry=14, rz=-9), (-0.9, 0, 5.4), sink=0.9))
    part = Mesh()
    box(part, -D, D * 0.35, -0.17, 0.17, -D, D, CO, bottom=True)
    put(W, A.lay(A.charred(part, rng, 0.3), rot(rx=6, ry=24, rz=33), (-4.4, 0, 0.6), sink=0.15))
    for i in range(3):
        a = V((-3.6 + 2.3 * i, 0.12, 7.4 + rng.uniform(-0.5, 0.5)))
        railing(W, a, a + V((1.9, 0.3, rng.uniform(-0.5, 0.5))), 0.9, RW, gap=0.9)
    pole = Mesh()
    mast(pole, 0.0)
    put(W, A.lay(pole, rot(rx=88, ry=52), (2.4, 0, 6.2), sink=0.02))
    for x, z, r, h in ((0.6, 4.0, 1.7, 1.2), (-3.4, -2.2, 1.6, 1.0), (3.2, 3.6, 1.2, 0.8)):
        A.heap(W, BRK, x, z, r, h, rng)
    box(F, S, OX, 0, 1.6, OZ0, OZ1, BRK)
    box(F, -3.6, 2.4, 0, 3.0, 4.4, 8.4, CR)
    md.wreck_cols += [col_box(S, OX, 0, 1.6, OZ0, OZ1), col_box(-3.6, 2.4, 0, 3.0, 4.4, 8.4)]


A.MODELS = [("control_tower", control_tower, "Control tower", 1024, 512)]
A.LIT = ("control_tower",)

if __name__ == "__main__":
    A.main()
