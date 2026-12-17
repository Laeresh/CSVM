"""Generates C2's city models: the suburb facade atlas (city_atlas.SUBURB), its ids texture, and per
resbuild house a model file with two or three near variants and a far box (city_blender.py holds the
conventions).

Each HOUSES entry holds measured numbers only (analysis/city-hulls/FINDINGS.md, "C2 house hull
census"): the wall rectangle's half sides, the eave and the top, the ridge's axis and half length
(a ridge as long as its wall is a gable, a shorter one a hip), the roof family its roof texture
belongs to and RGB, the area-weighted mean of every texel. C2 is a daylight chapter whose textures
paint no lit window, so the grade's target is that whole mean, where c5.py takes the unlit texels'.
The roof family sets the grade alone: the roof's faces wear a neutral cell, which each placement
colours from city_atlas.ROOF_PALETTE by its seed, the far box and every near variant alike.
STREET is the wall that faces the nearest street on most of the kind's lots, read from
C2/ground_layout.json (every house stands unturned in its template); the entrance stands on it.

A wall is built on the atlas's 4 m floor and then scaled to its eave (squash), so a house with a
2.4 m or a 3 m eave shows whole windows, as the original stretches one wall texture over each.
The far box is the measured profile alone. A near variant keeps the box's walls, carries the roof
past them over a cream fascia, and adds its recipe's pieces: an entrance of one of four kinds,
a ridge chimney or an outside stack, dormers, a bay window, a garage door, tile hoods over the
windows. A variant differs from its sisters in kind, and the runtime picks one per placement from
the stamp's seed. The original mesh keeps its collision, so every piece stays on the hull: at most
0.5 m of wall out of it, a porch roof or an awning 1.3 m, a dormer 0.9 m off its slope.
resbuild10, 1.43 m to its eave, is a garage. The flat-roofed kinds take city_blender's parapets and
roof dressing, and the shopfronts street awnings.

  .\\scripts\\MakeVegetationModel.ps1 -Folder city_models -Species c2 -NoRender
"""

import argparse
import os
import sys
import zlib

# No __pycache__ beside the shipped models.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402

import city_blender as cb  # noqa: E402

cb.A.use(cb.A.SUBURB)
RED, CREAM, BUFF, SHOP = 0, 1, 2, 3
# The neutral roof cells a placement colours by its seed (city_atlas.ROOF_PALETTE): tiles and flat roofs.
TILES, FLATS = cb.A.ROLLED_ROW, cb.A.ROLLED_ROW + 1
# TUNE. The roof's fall past the wall (its reach follows from the pitch), a gable's reach past its end
# wall, the fascia's height, and a chimney's rise over the ridge, in metres.
DROP, RAKE, FASCIA, CHIMNEY_RISE = 0.28, 0.35, 0.2, 0.6
# TUNE. A projecting block's reach out of its wall (a vestibule, a bay window), a garage front's, and a
# porch's or a portico's depth, in metres. The block is the most wall that stands where nothing collides.
PROUD, GARAGE_PROUD, PORCH = 0.5, 0.15, 1.3
# A block's wall top on the 4 m floor: over every row's window head, under the floor's solid band.
BLOCK_TOP = 3.3


def rect_part(r, t):
    """A wall rectangle and its ridge rectangle as a roof part: outline, tops, skipped edges."""
    return ([(r[0], r[2]), (r[1], r[2]), (r[1], r[3]), (r[0], r[3])],
            [(t[0], t[2]), (t[1], t[2]), (t[1], t[3]), (t[0], t[3])], ())


def roof(parts, y0, y1, drop=0.0, rake=0.0, fascia=0.0, ends=True):
    """The roof over each part (outline [(x, z), ...] at y0, the point each corner rises to at y1, the
    edges left out because another part's roof covers them). An edge whose corners move in carries a
    slope, which falls drop metres past the wall over a fascia; an edge whose corners do not is a
    gable end, a wall triangle on the solid band when ends is set, and the slopes beside it reach
    rake metres past it. Parts may cross: each hides the other's lower part."""
    def build(mesh, planes):
        for outline, tops, skip in parts:
            n = len(outline)
            turn = 1 if sum(outline[i][0] * outline[(i + 1) % n][1] - outline[(i + 1) % n][0] * outline[i][1]
                            for i in range(n)) > 0 else -1
            norm, run, over = [], [], []
            for i in range(n):
                (x0, z0), (x1, z1) = outline[i], outline[(i + 1) % n]
                d = np.array((z1 - z0, x0 - x1), float) * turn
                d /= np.linalg.norm(d)
                norm.append(d)
                run.append(float(np.dot(np.array(tops[i]) - np.array(outline[i]), -d)))
                over.append(0.0 if i in skip else drop * run[i] / (y1 - y0) if run[i] > 1e-6 else rake)
            low = [np.array(outline[i]) + norm[i - 1] * over[i - 1] + norm[i] * over[i] for i in range(n)]
            top = [np.array(tops[i]) + sum(norm[e] * over[e] for e in ((i - 1) % n, i) if run[e] <= 1e-6)
                   for i in range(n)]
            for i in range(n):
                j = (i + 1) % n
                if i in skip:
                    continue
                if run[i] > 1e-6:
                    pts = [(low[i][0], y0 - drop, low[i][1]), (low[j][0], y0 - drop, low[j][1]),
                           (top[j][0], y1, top[j][1]), (top[i][0], y1, top[i][1])]
                    edge = cb._v(pts[1]) - cb._v(pts[0])
                    el = np.linalg.norm(edge)
                    uvs = []
                    for p in pts:
                        q = cb._v(p) - cb._v(pts[0])
                        along = float(np.dot(q, edge / el))
                        uvs.append((along / cb.TW, float(np.linalg.norm(q - edge / el * along)) / cb.TW))
                    out = np.array((norm[i][0], 0.0, norm[i][1]))
                    mesh.face(pts, uvs, cb.ROOF, out + (0, 1, 0))
                    if fascia:
                        band = [pts[0], pts[1], (pts[1][0], pts[1][1] - fascia, pts[1][2]), (pts[0][0], pts[0][1] - fascia, pts[0][2])]
                        mesh.face(band, [(0, 0), (el / cb.TW, 0), (el / cb.TW, fascia / cb.TW), (0, fascia / cb.TW)], cb.METAL, out)
                elif fascia and y1 - y0 >= 1.9:
                    # A near model's gable end carries a dark attic vent under its peak, where the gable is tall enough.
                    mx, mz = (outline[i][0] + outline[j][0]) / 2, (outline[i][1] + outline[j][1]) / 2
                    a, b = np.array((mx, mz)) - abs(norm[i][::-1]) * 0.35, np.array((mx, mz)) + abs(norm[i][::-1]) * 0.35 + norm[i] * 0.06
                    boxed(mesh, (min(a[0], b[0]), max(a[0], b[0]), min(a[1], b[1]), max(a[1], b[1])),
                          y0 + 0.4 * (y1 - y0), y0 + 0.4 * (y1 - y0) + 0.7, cb.ROOF, RED)
                elif ends:
                    pts = [(outline[i][0], y0, outline[i][1]), (outline[j][0], y0, outline[j][1]), (tops[i][0], y1, tops[i][1])]
                    axis = 0 if abs(outline[i][0] - outline[j][0]) < 1e-6 else 2
                    sign = int(round(norm[i][0 if axis == 0 else 1]))
                    v0 = (round(y0 / cb.FLOOR) * cb.FLOOR - cb.SOLID) / cb.TW
                    uvs = [(planes.u(axis, pts[0][axis], sign, cb._v(p)), v0 + (p[1] - y0) / (y1 - y0) * 2 * cb.SOLID / cb.TW)
                           for p in pts]
                    mesh.face(pts, uvs, cb.WALL, np.array((norm[i][0], 0.0, norm[i][1])))
    return build


def squash(mesh, built, eave):
    """Scales everything up to the built eave onto the measured one and shifts the rest with it."""
    for pts, _, _ in mesh.faces:
        for p in pts:
            p[1] = p[1] * eave / built if p[1] <= built + 1e-6 else p[1] - built + eave


# ---- pieces. A wall piece wears the solid patch round a pier at a floor line: the stucco and no window.

def face(mesh, pts, out, cls=cb.ROOF, family=None):
    """A face mapped along its first edge in tile units, or on the solid patch when it is a wall. family
    puts it on that family's cells (a door leaf on the terracotta roof cell)."""
    e = cb._v(pts[1]) - cb._v(pts[0])
    e /= np.linalg.norm(e)
    k, v0 = (0.01, 0.5) if cls == cb.WALL else (1 / cb.TW, 0.0)
    uvs = []
    for p in pts:
        q = cb._v(p) - cb._v(pts[0])
        a = float(np.dot(q, e))
        uvs.append((a * k, v0 + float(np.linalg.norm(q - e * a)) * k))
    mesh.face(pts, uvs, cls, np.array(out, float), family)


def boxed(mesh, rect, y0, y1, cls=cb.METAL, family=None, top=True):
    """A box (x0, x1, z0, z1) of one surface class, its top too."""
    piece = cb.Mesh()
    cb.box(piece, *rect, y0, y1, top=top, cls=cls)
    for pts, uvs, _ in piece.faces:
        if cls == cb.WALL:
            uvs = [((u - round(u)) * 0.1, 0.5 + (v - np.floor(v) - 0.5) * 0.1) for u, v in uvs]
        if family is not None:
            mesh.family[len(mesh.faces)] = family
        mesh.faces.append((pts, uvs, cls))


def wall_of(rects, side):
    """The footprint's outline run on side ("x-", "x+", "z-", "z+"): the one farthest out, the longest there."""
    axis, sign = (0 if side[0] == "x" else 2), (1 if side[1] == "+" else -1)
    runs = [r for r in cb.outline(rects) if r[0] == axis and r[2] == sign]
    far = max(r[1] * sign for r in runs)
    return max((r for r in runs if abs(r[1] * sign - far) < 1e-6), key=lambda r: r[4] - r[3])


class Side:
    """A wall run as a frame: s metres along it, d metres out of it. marks are the piers of its window
    grid (city_blender.Planes), which every facade row keeps solid 0.45 m to each side, and bays the
    spans between them, each a whole number of windows in every row."""

    def __init__(self, planes, run):
        self.axis, self.coord, self.sign, self.s0, self.s1 = run
        _, origin, self.step, _ = planes.map[(self.axis, round(self.coord, 2), self.sign)]
        k = float(cb._right(self.axis, self.sign)[2 if self.axis == 0 else 0])
        ts = sorted((k * self.s0, k * self.s1))
        marks = [origin + j * self.step for j in range(-80, 80)]
        self.marks = sorted(k * t for t in marks if ts[0] - 1e-6 <= t <= ts[1] + 1e-6)
        self.bays = list(zip(self.marks, self.marks[1:]))
        self.mid = (self.s0 + self.s1) / 2
        self.out = cb._normal(self.axis, self.sign)
        self.dir = cb._v((1, 0, 0) if self.axis == 2 else (0, 0, 1))

    def p(self, s, y, d=0.0):
        return (s, y, self.coord + self.sign * d) if self.axis == 2 else (self.coord + self.sign * d, y, s)

    def rect(self, a, b, d0, d1):
        c, e = sorted((self.coord + self.sign * d0, self.coord + self.sign * d1))
        return (a, b, c, e) if self.axis == 2 else (c, e, a, b)

    def inset(self, bay):
        """A bay less its piers' halves: the span that holds its windows whole in every row."""
        return bay[0] + 0.08 * self.step, bay[1] - 0.08 * self.step


def pent(mesh, side, a, b, y_wall, y_edge, depth, family, d0=0.0):
    """A lean-to of tiles over a..b of a wall, from y_wall at d0 out of it down to y_edge depth metres
    further, with cream ends."""
    face(mesh, [side.p(a, y_edge, d0 + depth), side.p(b, y_edge, d0 + depth), side.p(b, y_wall, d0), side.p(a, y_wall, d0)],
         side.out + (0, 1, 0), family=family)
    for s, k in ((a, -1), (b, 1)):
        face(mesh, [side.p(s, y_edge, d0), side.p(s, y_edge, d0 + depth), side.p(s, y_wall, d0)], side.dir * k, cb.METAL)


def block(mesh, planes, side, span, proud, tile, windows=False):
    """A block proud of its wall over one bay, under a lean-to of tiles, on the 4 m floor (before the
    squash). Its front is stucco, or with windows the wall's own facade moved out, a bay window."""
    a, b = span
    front = [side.p(a, 0, proud), side.p(b, 0, proud), side.p(b, BLOCK_TOP, proud), side.p(a, BLOCK_TOP, proud)]
    if windows:
        mesh.face(front, [(planes.u(side.axis, side.coord, side.sign, cb._v(side.p(s, 0))), y / cb.TW)
                          for s, y in ((a, 0), (b, 0), (b, BLOCK_TOP), (a, BLOCK_TOP))], cb.WALL, side.out)
    else:
        face(mesh, front, side.out, cb.WALL)
    for s, k in ((a, -1), (b, 1)):
        face(mesh, [side.p(s, 0), side.p(s, 0, proud), side.p(s, BLOCK_TOP, proud), side.p(s, BLOCK_TOP)], side.dir * k, cb.WALL)
    pent(mesh, side, a - 0.1, b + 0.1, BLOCK_TOP + 0.35, BLOCK_TOP - 0.15, proud + 0.35, tile)


def door(mesh, side, m, head, leaf, tile, d0=0.0, alone=True):
    """A door at a pier: a dark leaf in a cream frame, and when it stands alone a step and a tile hood."""
    boxed(mesh, side.rect(m - 0.55, m + 0.55, d0, d0 + 0.04), 0.0, head + 0.1)
    boxed(mesh, side.rect(m - 0.45, m + 0.45, d0 + 0.04, d0 + 0.09), 0.15, head, cb.ROOF, leaf)
    if alone:
        boxed(mesh, side.rect(m - 0.8, m + 0.8, d0, d0 + 0.7), 0.0, 0.15)
        pent(mesh, side, m - 0.8, m + 0.8, head + 0.5, head + 0.25, 0.55, tile, d0)


def porch(mesh, side, m, half, top, tile):
    """An open porch: a lean-to of tiles on cream posts over a low floor, half metres to each side of the door."""
    a, b = max(side.s0 + 0.15, m - half), min(side.s1 - 0.15, m + half)
    pent(mesh, side, a, b, top, top - 0.25, PORCH, tile)
    face(mesh, [side.p(a, top - 0.4, PORCH), side.p(b, top - 0.4, PORCH), side.p(b, top - 0.25, PORCH), side.p(a, top - 0.25, PORCH)],
         side.out, cb.METAL)
    n = max(2, int(round((b - a) / 2.6)) + 1)
    for i in range(n):
        s = a + 0.12 + i * (b - a - 0.24) / (n - 1)
        boxed(mesh, side.rect(s - 0.09, s + 0.09, PORCH - 0.22, PORCH - 0.04), 0.15, top - 0.4, top=False)
    boxed(mesh, side.rect(a, b, 0, PORCH), 0.0, 0.15)


def portico(mesh, side, m, top, tile):
    """A gabled hood on two posts over the door, its ridge square to the wall."""
    w, y0 = 1.3, top - 0.6
    for k in (-1, 1):
        face(mesh, [side.p(m + k * w, y0, PORCH), side.p(m, top, PORCH), side.p(m, top), side.p(m + k * w, y0)],
             side.dir * k + (0, 1, 0), family=tile)
        s = m + k * (w - 0.2)
        boxed(mesh, side.rect(s - 0.09, s + 0.09, PORCH - 0.3, PORCH - 0.12), 0.15, y0, top=False)
    face(mesh, [side.p(m - w, y0, PORCH), side.p(m + w, y0, PORCH), side.p(m, top, PORCH)], side.out, cb.METAL)
    boxed(mesh, side.rect(m - w, m + w, 0, PORCH), 0.0, 0.15)


def chimney(mesh, ridge, eave, top, pick):
    """A stucco chimney a third along the ridge and 0.9 m off it, from inside the roof to over the ridge,
    under a cream cap."""
    (x0, z0), (x1, z1) = ridge
    t = 0.3 if pick % 2 else 0.7
    side = 0.9 if (pick // 2) % 2 else -0.9
    along_x = abs(x1 - x0) >= abs(z1 - z0)
    cx, cz = x0 + (x1 - x0) * t + (0 if along_x else side), z0 + (z1 - z0) * t + (side if along_x else 0)
    w, d = (0.5, 0.35) if along_x else (0.35, 0.5)
    boxed(mesh, (cx - w, cx + w, cz - d, cz + d), eave, top + CHIMNEY_RISE, cb.WALL, top=False)
    boxed(mesh, (cx - w - 0.1, cx + w + 0.1, cz - d - 0.1, cz + d + 0.1), top + CHIMNEY_RISE, top + CHIMNEY_RISE + 0.12)


def stack(mesh, side, c, eave, top):
    """An outside chimney at c along a wall: a broad breast to under the eave, a flue on to top, a cream cap."""
    boxed(mesh, side.rect(c - 0.75, c + 0.75, 0.0, 0.45), 0.0, eave - 0.4, cb.WALL)
    boxed(mesh, side.rect(c - 0.45, c + 0.45, -0.3, 0.4), eave - 0.4, top, cb.WALL, top=False)
    boxed(mesh, side.rect(c - 0.55, c + 0.55, -0.4, 0.5), top, top + 0.12)


def dormer(mesh, side, c, eave, tan, tile, a=0.9, w=0.7, front=0.8, peak=0.3):
    """A small gabled dormer on the slope over a wall, at c along it, its front a metres in from the wall:
    a stucco front with a dark pane, two cheeks, and two tile slopes running back into the roof."""
    y0 = eave + a * tan
    y1, y2 = y0 + front, y0 + front + peak
    b1, b2 = a + front / tan, a + (front + peak) / tan

    def at(s, y, d):
        return side.p(s, y, -d)

    face(mesh, [at(c - w, y0, a), at(c + w, y0, a), at(c + w, y1, a), at(c - w, y1, a)], side.out, cb.WALL)
    face(mesh, [at(c - w, y1, a), at(c + w, y1, a), at(c, y2, a)], side.out, cb.WALL)
    face(mesh, [at(c - 0.4, y0 + 0.15, a - 0.03), at(c + 0.4, y0 + 0.15, a - 0.03), at(c + 0.4, y1 - 0.05, a - 0.03),
                at(c - 0.4, y1 - 0.05, a - 0.03)], side.out, family=SHOP)
    for k in (-1, 1):
        e = c + k * w
        face(mesh, [at(e, y0, a), at(e, y1, a), at(e, y1, b1)], side.dir * k, cb.WALL)
        face(mesh, [at(e, y1, a), at(c, y2, a), at(c, y2, b2), at(e, y1, b1)], side.dir * k + (0, 1, 0), family=tile)


# ---- recipes. A near variant is one of these, chosen per house so its variants differ in kind.

DOOR = dict(entry="door", chimney="ridge", hoods=True)
PORCH_END = dict(entry="porch", chimney="end")
PORCH_RIDGE = dict(entry="porch", chimney="ridge", bay=True)
PORTICO = dict(entry="portico", chimney="end", bay=True)
PORTICO_HOODS = dict(entry="portico", chimney="ridge", hoods=True)
VESTIBULE = dict(entry="vestibule", chimney="end", hoods=True)
DORMERS = dict(entry="porch", span=0.5, chimney="ridge", dormers=2)
DORMER = dict(entry="door", chimney="end", dormers=1, bay=True)
GARAGE = dict(entry="door", chimney="ridge", garage=True)
GARAGE_PORTICO = dict(entry="portico", chimney="end", garage=True)
# The shopfronts: a parapet and a roof kit each, one long canvas awning or one per bay.
SHOP_LONG = dict(flat=dict(parapet=0.5, kit=[("bulkhead", (0.5, 0.2)), ("vent",), ("vent",), ("vent",)]), awnings="long", canvas=RED)
SHOP_BAYS = dict(flat=dict(parapet=0.8, raised=0.6, kit=[("chimney", (0.9, 0.5)), ("vent",), ("vent",)]), awnings="bays", canvas=BUFF)
# The flat stucco house: a low parapet and a roof chimney, or a taller parapet and an outside stack.
FLAT_PORCH = dict(PORCH_RIDGE, flat=dict(parapet=0.3, kit=[("chimney", (0.1, 0.5)), ("vent",)]))
FLAT_VESTIBULE = dict(VESTIBULE, flat=dict(parapet=0.6, kit=[("vent",), ("vent",)]))


def pitched(hx, hz, eave, top, axis, half):
    """A house of one wall rectangle under a ridge along axis of half length half, centred."""
    r = (-hx, hx, -hz, hz)
    t = (-half, half, 0.0, 0.0) if axis == "x" else (0.0, 0.0, -half, half)
    return dict(rects=[r], eave=eave, top=top, tip=t, parts=[rect_part(r, t)], ridge=((t[0], t[2]), (t[1], t[3])),
                gable=abs(half - (hx if axis == "x" else hz)) < 0.01)


def flat(rects, eave):
    return dict(rects=rects, eave=eave, top=eave)


# resbuild17, a T: the main block under a gable along x, the wing under a gable along z whose ridge
# runs on to the main ridge, so its slopes make the valleys. The wing's inner edge carries no roof.
MAIN17, WING17 = (-6.36, 6.14, -0.53, 7.47), (-3.86, 4.14, -7.78, -0.53)
T17 = dict(rects=[MAIN17, WING17], eave=4, top=7, ridge=((-6.36, 3.47), (6.14, 3.47)), gable=True, parts=[
    rect_part(MAIN17, (-6.36, 6.14, 3.47, 3.47)),
    ([(-3.86, -7.78), (4.14, -7.78), (4.14, -0.53), (-3.86, -0.53)],
     [(0.14, -7.78), (0.14, -7.78), (0.14, 3.47), (0.14, 3.47)], (2,))])
# resbuild19, an L under hips whose ridge is an L through (5.3, 0), (0, 0) and (0, 6.7).
L19 = dict(rects=[(-2.75, 6.75, -2.75, 2.75), (-2.75, 2.75, 2.75, 8.25)], eave=3, top=4, ridge=((0.0, 0.0), (5.3, 0.0)), gable=False, parts=[
    ([(-2.75, -2.75), (6.75, -2.75), (6.75, 2.75), (2.75, 2.75), (2.75, 8.25), (-2.75, 8.25)],
     [(0.0, 0.0), (5.3, 0.0), (5.3, 0.0), (0.0, 0.0), (0.0, 6.7), (0.0, 6.7)], ())])
# The shopfronts are an L of two rectangles (resbuild14 is resbuild13 mirrored in x).
SHOP13 = [(-6.38, 8.94, 1.27, 14.58), (-3.14, 8.94, -17.44, 1.27)]
SHOP14 = [(-8.94, 3.14, -17.44, 14.58), (3.14, 6.38, 1.27, 14.58)]

# Three variants where a kind is placed most or stands twice on a tile (04, 11, 26), two elsewhere.
HOUSES = {
    "resbuild01": dict(pitched(5.34, 9.22, 4, 7, "z", 6.99), roof=RED, rgb=(123, 110, 113), street="x-", near=(GARAGE, DORMERS)),
    "resbuild02": dict(pitched(4.75, 8.2, 4, 7, "z", 6.21), roof=RED, rgb=(124, 112, 115), street="z+", near=(PORCH_END, DORMER)),
    "resbuild03": dict(pitched(4.75, 9.5, 4, 7, "z", 7.19), roof=CREAM, rgb=(193, 186, 180), street="z+", near=(VESTIBULE, DORMERS)),
    "resbuild04": dict(pitched(4.75, 9.5, 4, 7, "z", 7.19), roof=RED, rgb=(124, 111, 114), street="z+",
                       near=(PORTICO, PORCH_END, DORMER)),
    "resbuild05": dict(pitched(6.4, 10.87, 4, 5.98, "z", 5.91), roof=BUFF, rgb=(181, 167, 150), street="z+", near=(GARAGE, PORCH_RIDGE)),
    "resbuild06": dict(pitched(7.5, 7.54, 4, 6.47, "x", 4.07), roof=CREAM, rgb=(194, 187, 180), street="x+",
                       near=(GARAGE_PORTICO, VESTIBULE)),
    "resbuild07": dict(pitched(6.46, 4.5, 3, 5, "x", 6.46), roof=RED, rgb=(126, 115, 118), street="x-", near=(PORCH_END, PORTICO_HOODS)),
    "resbuild08": dict(pitched(4, 4.5, 3, 5, "z", 4.5), roof=RED, rgb=(131, 121, 124), street="x-", near=(DOOR, PORCH_END)),
    "resbuild09": dict(pitched(7.26, 5.06, 3, 5, "x", 7.26), roof=BUFF, rgb=(180, 167, 151), street="z+", near=(PORCH_RIDGE, GARAGE)),
    "resbuild10": dict(pitched(3.72, 4.03, 1.43, 2.38, "x", 3.72), roof=RED, rgb=(120, 106, 108), street="x+", near=({}, {})),
    "resbuild11": dict(pitched(9.5, 4.5, 4, 7, "x", 9.5), roof=BUFF, rgb=(179, 167, 152), street="x+",
                       near=(PORCH_END, DORMER, VESTIBULE)),
    "resbuild12": dict(pitched(5.76, 5.54, 2.39, 3.98, "x", 5.76), roof=CREAM, rgb=(194, 187, 180), street="x+",
                       near=(PORTICO_HOODS, GARAGE)),
    "resbuild13": dict(flat(SHOP13, 4.68), family=SHOP, roof=SHOP, rgb=(124, 119, 99), street="z-", long="x+", near=(SHOP_LONG, SHOP_BAYS)),
    "resbuild14": dict(flat(SHOP14, 4.68), family=SHOP, roof=SHOP, rgb=(124, 119, 99), street="z-", long="x-", near=(SHOP_BAYS, SHOP_LONG)),
    "resbuild15": dict(pitched(4.22, 6.43, 2.89, 4.89, "z", 6.43), roof=RED, rgb=(126, 115, 118), street="x-", near=(GARAGE, PORCH_END)),
    "resbuild16": dict(pitched(4.79, 6, 2.39, 3.98, "x", 4.79), roof=BUFF, rgb=(180, 167, 151), street="x-",
                       near=(PORCH_RIDGE, GARAGE_PORTICO)),
    "resbuild17": dict(T17, roof=RED, rgb=(125, 115, 117), street="z+", near=(DORMERS, GARAGE_PORTICO)),
    "resbuild18": dict(pitched(4, 4, 3, 5, "z", 4), roof=CREAM, rgb=(187, 182, 177), street="z+", near=(PORTICO, VESTIBULE)),
    "resbuild19": dict(L19, roof=RED, rgb=(124, 117, 119), street="z+", near=(DOOR, PORCH_END)),
    "resbuild20": dict(pitched(4.09, 5.68, 4, 5.98, "z", 3.09), roof=RED, rgb=(131, 121, 124), street="z+", near=(DOOR, PORTICO)),
    "resbuild21": dict(pitched(7.5, 4.5, 4, 6.47, "x", 4.07), roof=BUFF, rgb=(179, 167, 152), street="x+", near=(PORCH_END, VESTIBULE)),
    "resbuild22": dict(pitched(9.5, 4.5, 4, 7, "x", 9.5), roof=CREAM, rgb=(190, 184, 179), street="x+", near=(DORMERS, PORTICO)),
    "resbuild23": dict(pitched(5, 4.5, 3, 5, "x", 5), roof=RED, rgb=(129, 119, 121), street="x-", near=(VESTIBULE, PORCH_RIDGE)),
    "resbuild24": dict(pitched(8, 4.5, 3, 5, "x", 8), roof=BUFF, rgb=(180, 167, 151), street="x-", near=(PORTICO, DOOR)),
    # The flat stucco house: a terracotta house's walls under the shopfront family's flat roof cell.
    "resbuild25": dict(flat([(-6, 6, -5.5, 5.5)], 4), family=RED, roof=SHOP, rgb=(132, 133, 129), street="z-",
                       near=(FLAT_PORCH, FLAT_VESTIBULE)),
    "resbuild26": dict(pitched(9.5, 4, 6, 8, "x", 9.5), roof=RED, rgb=(136, 128, 132), street="x+",
                       near=(PORCH_END, PORTICO_HOODS, VESTIBULE)),
    "resbuild27": dict(pitched(3.98, 3.58, 2.39, 3.98, "x", 3.98), roof=CREAM, rgb=(189, 183, 178), street="z-", near=(DOOR, PORCH_END)),
}


def plan(model, planes, h, v, k):
    """Where a variant's pieces stand: the door's pier or the vestibule's bay on the street wall, the garage
    in a bay the door's step does not reach, tile hoods over the bays left, the bay window on a side wall
    beside the street, the stack on a ridge end clear of both."""
    front = Side(planes, wall_of(h["rects"], h["street"]))
    out = dict(front=front)
    free = list(front.bays)
    piers = sorted((m for m in front.marks if front.s0 + 0.5 < m < front.s1 - 0.5), key=lambda m: (abs(m - front.mid), m))
    if v.get("entry") == "vestibule":
        bay = free.pop((len(free) - 1 + k) // 2 % len(free))
        out["vestibule"], out["m"] = front.inset(bay), (bay[0] + bay[1]) / 2
    else:
        out["m"] = piers[k % 2 % len(piers)] if piers else front.mid
        if v.get("entry") == "porch":
            free = [b for b in free if min(abs(b[0] - out["m"]), abs(b[1] - out["m"])) > v.get("span", 0.95) * front.step - 1]
    if v.get("garage"):
        clear = [b for b in free if min(abs(b[0] - out["m"]), abs(b[1] - out["m"])) > 1]
        assert clear, "%s: no bay for a garage clear of the door" % model
        bay = max(clear, key=lambda b: abs((b[0] + b[1]) / 2 - out["m"]))
        free.remove(bay)
        out["garage"] = front.inset(bay)
    out["hoods"] = [front.inset(b) for b in free] if v.get("hoods") else []
    turned = ("z-", "z+") if h["street"][0] == "x" else ("x-", "x+")
    if v.get("bay"):
        out["bay_side"] = turned[k % 2]
        side = Side(planes, wall_of(h["rects"], out["bay_side"]))
        out["bay"] = side, side.inset(min(side.bays, key=lambda b: abs((b[0] + b[1]) / 2 - front.coord)))
    if "ridge" in h:
        (x0, z0), (x1, z1) = h["ridge"]
        along_x = abs(x1 - x0) >= abs(z1 - z0)
        ends, eaves = (("x-", "x+"), ("z-", "z+")) if along_x else (("z-", "z+"), ("x-", "x+"))
        ends = [e for e in ends if e not in (h["street"], out.get("bay_side"))]
        out["end"] = Side(planes, wall_of(h["rects"][:1], ends[k % len(ends)])), (z0 if along_x else x0)
        # Dormers stand on the slope over the street wall, or on a slope beside a street end.
        out["slope"] = Side(planes, wall_of(h["rects"][:1], h["street"] if h["street"] in eaves else eaves[k % 2]))
        out["run"] = abs(out["slope"].coord - (z0 if along_x else x0))
        out["ridge_s"] = sorted((x0, x1) if along_x else (z0, z1))
    else:
        # A flat house's stack stands on the wall opposite its street.
        back = Side(planes, wall_of(h["rects"], h["street"][0] + "+-"[h["street"][1] == "+"]))
        out["end"] = back, back.mid + 0.25 * (back.s1 - back.s0)
    return out


def before(mesh, planes, h, v, p, tile):
    """A variant's pieces that hold or cover windows, on the 4 m floor, so the squash moves them with their wall."""
    front = p["front"]
    if "vestibule" in p:
        block(mesh, planes, front, p["vestibule"], PROUD, tile)
    if "garage" in p:
        block(mesh, planes, front, p["garage"], GARAGE_PROUD, tile)
    if "bay" in p:
        block(mesh, planes, p["bay"][0], p["bay"][1], PROUD, tile, windows=True)
    for a, b in p["hoods"]:
        pent(mesh, front, a, b, BLOCK_TOP, BLOCK_TOP - 0.3, 0.45, tile)
    if "awnings" in v:
        long = Side(planes, wall_of(h["rects"], h["long"]))
        near = sorted(long.bays, key=lambda b: abs(b[0] - front.coord))
        if v["awnings"] == "long":
            spans = [(front, front.s0 + 0.4, front.s1 - 0.4), (long, min(b[0] for b in near[:3]) + 0.4, max(b[1] for b in near[:3]) - 0.4)]
        else:
            spans = [(front,) + front.inset(b) for b in front.bays] + [(long,) + long.inset(b) for b in near[0:6:2]]
        piece = cb.Mesh()
        for side, a, b in spans:
            cb.awning(side.axis, side.sign, side.coord, a, b, BLOCK_TOP, BLOCK_TOP - 0.55, 0.9)(piece, None)
        for pts, uvs, cls in piece.faces:
            mesh.family[len(mesh.faces)] = v["canvas"]
            mesh.faces.append((pts, uvs, cls))


def after(mesh, h, v, k, p, storey, tile, pick):
    """A variant's pieces at their own size, on the measured heights."""
    eave, top, front, m = h["eave"], h["top"], p["front"], p["m"]
    head, leaf = min(2.05, storey - 0.55), (RED, SHOP)[k % 2] if h["roof"] != SHOP else (SHOP, RED)[k % 2]
    entry = v.get("entry")
    if entry or "awnings" in v:
        door(mesh, front, m, head, leaf, tile, PROUD if entry == "vestibule" else 0.0, alone=entry == "door")
    if entry == "vestibule":
        boxed(mesh, front.rect(m - 0.8, m + 0.8, PROUD, PROUD + 0.6), 0.0, 0.15)
    elif entry == "porch":
        porch(mesh, front, m, v.get("span", 0.95) * front.step, storey - 0.3, tile)
    elif entry == "portico":
        portico(mesh, front, m, storey - 0.3, tile)
    if "garage" in p:
        a, b = p["garage"]
        boxed(mesh, front.rect(a + 0.3, b - 0.3, GARAGE_PROUD, GARAGE_PROUD + 0.06), 0.0, min(2.1, 0.75 * storey), cb.ROOF, leaf)
    if v.get("chimney") == "ridge" and "ridge" in h:
        chimney(mesh, h["ridge"], eave, top, pick + k)
    elif v.get("chimney") == "end":
        stack(mesh, *p["end"], eave, top + CHIMNEY_RISE if h.get("gable") else eave + 1.5)
    if v.get("dormers"):
        side, tan = p["slope"], (top - eave) / p["run"]
        lo, hi = p["ridge_s"]
        mid, reach = (lo + hi) / 2, max(1.6, 0.4 * (hi - lo) / 2)
        for c in ((mid - reach, mid + reach) if v["dormers"] == 2 else (mid + (reach if k % 2 else -reach) * 0.6,)):
            dormer(mesh, side, c, eave, tan, tile)


def garage(mesh, front, h, k):
    """resbuild10's doors, in the gable end that faces the street: one wide door, or two leaves under a roof vent."""
    c = front.mid
    boxed(mesh, front.rect(c - 1.45, c + 1.45, 0.0, 0.04), 0.0, 1.9)
    if k % 2 == 0:
        boxed(mesh, front.rect(c - 1.3, c + 1.3, 0.04, 0.09), 0.0, 1.8, cb.ROOF, SHOP)
    else:
        for s in (-1, 1):
            boxed(mesh, front.rect(c + s * 0.7 - 0.6, c + s * 0.7 + 0.6, 0.04, 0.09), 0.0, 1.8, cb.ROOF, BUFF)
        boxed(mesh, (-0.3, 0.3, -0.3, 0.3), h["top"] - 0.15, h["top"] + 0.3)


def build(model, h):
    """The far box and the near variants of one house, on the measured heights."""
    family, eave, top = h.get("family", h["roof"]), h["eave"], h["top"]
    built = eave if eave < 2 else cb.FLOOR * max(1, round(eave / cb.FLOOR))
    crest = built + top - eave
    profile = [(0, h["rects"]), (built, h["rects"])]
    bands = None
    if "tip" in h:
        # One rectangle to its ridge is city_blender's own slope, its gable ends walls.
        profile.append((crest, [h["tip"]]))
    elif "parts" in h:
        profile.append((crest, [(0.0, 0.0, 0.0, 0.0)]))
        bands = {built: roof(h["parts"], built, crest)}
    far = cb.Mesh()
    planes = cb.planes_for(profile, family)
    cb.build_profile(far, planes, profile, gables=True, bands=bands)
    pick = zlib.crc32(model.encode())
    # Added tiles roll with the roof, so a porch wears its house's colour.
    tile = TILES
    nears = []
    for k, v in enumerate(h["near"]):
        if "parts" in h:
            near = cb.Mesh()
            near.faces = [([q.copy() for q in pts], uvs, cls) for pts, uvs, cls in far.faces if cls != cb.ROOF]
        else:
            near = cb.near_model(profile, family, v["flat"], np.random.default_rng([pick, k]))
        if eave < 2:
            roof(h["parts"], eave, top, DROP, RAKE, FASCIA, ends=False)(near, planes)
            garage(near, Side(planes, wall_of(h["rects"], h["street"])), h, k)
        else:
            p = plan(model, planes, h, v, k)
            before(near, planes, h, v, p, tile)
            squash(near, built, eave)
            if "parts" in h:
                roof(h["parts"], eave, top, DROP, RAKE, FASCIA, ends=False)(near, planes)
            after(near, h, v, k, p, cb.FLOOR * eave / built, tile, pick // 4)
        # The original's collision is the hull: nothing stands further out of the footprint than a porch.
        out = max(min(max(r[0] - q[0], q[0] - r[1], r[2] - q[2], q[2] - r[3], 0.0) for r in h["rects"])
                  for pts, _, _ in near.faces for q in pts)
        assert out <= PORCH + 0.01, "%s near%d stands %.2f m out of its hull" % (model, k, out)
        nears.append(near)
    squash(far, built, eave)
    for mesh in [far] + nears:
        for n, f in enumerate(mesh.faces):
            if f[2] == cb.ROOF and n not in mesh.family:
                mesh.family[n] = FLATS if h["roof"] == SHOP else TILES
    return family, far, nears


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.dirname(os.path.abspath(__file__)))
    p.add_argument("--only", nargs="*", help="houses to write (the atlas is always written)")
    # Accepted for the runner's sake, as c5.py does.
    p.add_argument("--render")
    p.add_argument("--data-root")
    p.add_argument("--chapter", default="C2", choices=["C2"])
    return p.parse_args(argv)


def main():
    args = parse_args()
    cb.vb.reset_scene()
    means = cb.write_atlas(args.out, args.chapter)
    # The grade reads each roof at its texture's luma: the cells stand darker than that for the light
    # (city_atlas.SUBURB_ROOF_LIFT), and a grade that took them as painted would lift the walls for it.
    means = [(wall, tiles * cb.A.SUBURB_LIFT / lift) for (wall, tiles), lift in zip(means, cb.A.SUBURB_ROOF_LIFT)]
    for model, h in HOUSES.items():
        if args.only and model not in args.only:
            continue
        family, far, nears = build(model, h)
        factor = cb.grade(far, family, h["rgb"], means, h["roof"])
        mat = cb.grade_material(model, factor)
        objs = [cb.to_object("near%d" % i, m, family, mat) for i, m in enumerate(nears)]
        objs.append(cb.to_object("far", far, family, mat))
        path = cb.export(objs, args.out, args.chapter, model)
        print("CITY %s: %s, far %d triangles; family %d, roof %d; grade %.4f %.4f %.4f; %s (%d bytes)" % (
            model, ", ".join("near%d %d" % (i, m.triangles()) for i, m in enumerate(nears)), far.triangles(),
            family, h["roof"], *factor, path, os.path.getsize(path)))
        for o in objs:
            me = o.data
            cb.bpy.data.objects.remove(o)
            cb.bpy.data.meshes.remove(me)
        cb.bpy.data.materials.remove(mat)


main()
