"""Generates C2's block floor for the Enhanced suburbs: per residential paint, three or four floor
variants, each a 512 x 512 sRGB image covering one 128 m tile in the template's own UV (+U right,
+V down the image), and beside each the layout it was painted from, for the dressing stamper.

Reads only C2/ground_layout.json (analysis/c5-ground/export_layout.py --chapter C2); no game file.
The masks, the raster painter, the PNG and the layout writers are c5_ground.py's.

A block is laid out the way a 1930s Los Angeles suburb reads from the air. Past each kerb lie a
grass parkway and a sidewalk. Behind them the block is cut into one parcel per house, by straight
cuts through the gaps between the houses the template stands (split), so every house keeps its own
ground. A gap wide enough in a deep block becomes a service lane, which the houses beside it front.
A parcel has a front lawn with a walk to the door, a driveway down one side to a garage pad, shrub
beds under the front wall, a fenced or hedged back yard with a patio or a vegetable patch, and the
ground a house does not need is cut off as vacant lots, dry lawns, garden plots and orchards. It is
dry ground: most lawns are dry, and trees are few, single or in small groups. No canopy is painted.
A tree is a layout cell the dressing stands a tree on, and the image holds only a soft shadow under
it. The spots where the template stands its palm cards stay unpaved.

resblock1 and resblock2 are one block per tile inside the street cross on the tile edges. A
transition paint (resblock_trans1 to 4) holds a main block between its two through streets and the
street that ends inside the tile, and a 20 m row of lots past the inner street with sand behind it,
the first 10 m of it the floor's own, so the shade the paint bakes along its lawn's edge is covered.
The image paints the streets as well (index.json's streets), in place of the paint's 128 px aerial
asphalt: worn asphalt with a kerb line and a gutter, a dashed white centre line, crosswalk lines
where the sidewalks cross and a stop line on each approach, the same in every variant and paint so
a street runs unbroken across any tile edge (pave_streets). A transition paint's ending street and
stub are painted too. Its sand is no floor: the image is transparent over it (alpha 0, faded in
over 4 m), which keeps the paint. A square paint's image has no alpha channel.

The ground colours are the paint's own, measured as numbers from the six residential textures
(KINDS), so the floor sits with the ground around it. C2 is a daylight chapter: index.json says
lamp_pools false, since the paint holds no lamp light to keep.

Every variant keeps the same houses and streets and rolls its own cuts, lane, driveways, yards and
plots from a fixed seed, so a rerun writes the same bytes.

  py -I CSVM\\data\\city_models\\c2_ground.py [--out <dir>]

Outputs, in C2/ground unless --out names another folder:
- <paint>-<paint>-<n>.png.bin, the floor (.bin, as every image under data/).
- <paint>-<paint>-<n>.json, the layout, see CONVENTIONS.
- index.json, each combination's variant count and file names.
"""

import argparse
import json
import os
import sys
import zlib

# No __pycache__ beside the shipped data.
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import numpy as np  # noqa: E402

import c5_ground as G  # noqa: E402
import city_atlas as A  # noqa: E402

LAYOUT = os.path.join(HERE, "C2", "ground_layout.json")
OUT = os.path.join(HERE, "C2", "ground")
SIZE = G.SIZE
TILE_M = 128.0
PXM = SIZE / TILE_M

PARK_M, WALK_M = 2.5, 1.5
FRONT_M = PARK_M + WALK_M
# A gap between houses this wide, in a block piece this deep, becomes a service lane.
LANE_M, LANE_GAP_M, LANE_DEPTH_M = 4.5, 8.0, 70.0
# The paint's lawn reaches this far past a transition paint's inner street; sand lies beyond.
OUTER_M = 20.0
# The paint's unbuilt street stub past the inner street, in metres from the ending street's centreline.
STUB_M = (58.0, 72.0)
# How far a paved cell keeps from a palm spot.
PALM_CLEAR_M = 1.5

# Per surface kind: its sRGB colour and the c5_ground pattern that shades it. Measured on the six
# resblock textures: asphalt is the mean of the grey street texels (145, 140, 133), sidewalk the
# light pavement lines (190, 190, 178), verge the grass strip past resblock1's kerb (99, 108, 58),
# lawn the sunlit green texels (mean 88 to 97, 99 to 106, 69 to 73; quartiles 74 to 115 in red),
# sand the transition paints' margin (159, 140, 105). The other kinds are set between those.
KINDS = {
    "sidewalk": ((190, 190, 178), "sidewalk"),
    "concrete": ((176, 174, 162), "concrete"),
    "asphalt": ((145, 140, 133), "asphalt"),
    "gravel": ((160, 150, 130), "gravel"),
    "dirt": ((146, 128, 98), "dirt"),
    "sand": ((159, 140, 105), "dirt"),
    "flagstone": ((152, 130, 112), "flagstone"),
    "verge": ((102, 106, 64), "lawn"),
    "lawn": ((88, 98, 64), "lawn"),
    "lawn_dry": ((122, 115, 76), "lawn"),
    "lawn_lush": ((74, 90, 58), "lawn"),
    "orchard": ((122, 114, 80), "dirt"),
    "bed": ((92, 78, 58), "bed"),
    "shrub": ((54, 74, 46), "gravel"),
}
HEDGE = (48, 68, 42)
FENCE, WALL = 0.66, 1.22
# The paint bakes each house's and tree's shadow toward -U +V, its dark texels a mean of (15, 22, 27)
# against the lawn's (90, 102, 68). The floor casts them along C2's sun, which lights the houses'
# walls from -Z and a little +X (the weather log line's 166 degrees of yaw), 1.3 of a house's height
# long, and bluish as the paint's are.
SHADOW_DIR, SHADOW_LEN = (-0.24, 0.97), 1.3
HOUSE_SHADE = np.array((0.36, 0.40, 0.48))
# The floor paints no canopy: the dressing stands a tree at each tree cell, a model near and a flat
# crown far. The image keeps a soft shadow under the crown's middle, this dark at the trunk, so a
# near tree stands on shaded ground.
TREE_SHADE, TREE_SHADE_R = 0.74, 0.6
# The share of a block's ground under tree crowns, by paint. C2 is dry ground: single trees and
# small groups, far short of the paint's dark texels (0.22 to 0.31 of a tile).
CROWN_SHARE = {"resblock1": 0.04, "resblock2": 0.09}
CROWN_SHARE_TRANS = 0.06
# A crown's radius: 5 to 9 m across, an orchard's citrus 3 to 4 m.
CROWN_M, CITRUS_M = (2.5, 4.5), (1.5, 2.0)
# The street markings, white paint worn thin: a centre line DASH_HALF_M each side of the centreline,
# dashed on a DASH_M period (a sixteenth of the tile) and kept DASH_CLEAR_M off a crossing street's
# kerb; two crosswalk lines either side of where the sidewalk crosses, and a stop line, by their
# distance from that kerb.
PAINT, MARK = (214, 212, 200), 0.62
DASH_HALF_M, DASH_M, DASH_CLEAR_M = 0.25, 8.0, 9.0
WALK_AT_M, STOP_AT_M = (2.0, 4.0), 5.5
GUTTER = 0.9
# Past a transition paint's row of lots the floor paints its own sand this far, then fades into the
# kept paint over SAND_FADE_M, so the dark shade the paint bakes along its lawn's edge lies under it.
APRON_M, SAND_FADE_M = 10.0, 4.0

LAWNS = (("lawn", 0.30), ("lawn_lush", 0.08), ("lawn_dry", 0.62))
YARDS = (("lawn", 0.20), ("lawn_lush", 0.06), ("lawn_dry", 0.34), ("dirt", 0.26), ("plot", 0.14))
DRIVES = (("concrete", 0.5), ("ribbon", 0.25), ("gravel", 0.15), ("dirt", 0.10))
BOUNDS = (("fence", 0.5), ("hedge", 0.25), ("wall", 0.07), ("none", 0.18))
VACANT = (("orchard", 0.08), ("plots", 0.08), ("lawn", 0.18), ("dirt", 0.66))
# (paint, variants): four for the two block paints that cover 9.5 of the 12 km2, three for the rest.
COMBOS = (("resblock1", 4), ("resblock2", 4), ("resblock_trans1", 3), ("resblock_trans2", 3),
          ("resblock_trans3", 3), ("resblock_trans4", 3))

CONVENTIONS = dict(
    uv="as ground_layout.json: u along the image's columns, v down its rows, one unit per 128 m tile",
    cells="the surfaces in paint order, a later one over an earlier one, rect [u0, v0, u1, v1]; region verge (the "
          "grass parkway past a kerb), sidewalk, lane (a service lane through the block), lawn (a house's whole "
          "parcel, its front and side lawn where nothing lies over it), yard (the back yard behind the fence "
          "return), drive (a driveway, kerb to garage pad; a ribbon one is two strips over a drive cell), pad (the "
          "paved garage pad at a driveway's end), path (the walk to the door), patio, bed (shrubs under the front "
          "wall, vegetable rows), plot (ground cut off a parcel: orchard, garden plots, lawn or vacant dirt), "
          "tree (one tree for the dressing to stand, no canopy is painted: its rect is the crown's square box, the "
          "trunk at its middle, its side the crown's diameter, 5 to 9 m, 3 to 4 m in an orchard; clear of lots, "
          "paving, lanes, the parkway and the palm spots, and no crown's middle lies under another), sand (the "
          "floor's own sand past a transition paint's row of lots), street (a street no band of ground_layout "
          "holds: a transition paint's ending street and its stub), keep (the paint shows here, the image is "
          "transparent: a transition paint's sand); lot is the ground_layout lot index the "
          "cell belongs to; a cell can run under a lot, so test a stamp against the lots",
    lines="fence, hedge (painted 1 m wide) or wall on a parcel line, cut where it crosses a lot, a street or kept "
          "paint; no line is listed twice",
    paths="worn footpaths as polylines, cut the same way")


def unit(kind):
    return np.array(KINDS[kind][0], float)


def pattern(kind, h, w, rng):
    return G._pattern(KINDS[kind][1], h, w, rng)


class Plan:
    """One variant being laid out, in image metres (x along u, y down v): the layout, the palm spots,
    the parcel lines already fenced, and the painted trees."""

    def __init__(self, rng, palms):
        self.L, self.rng, self.palms = G.Layout(), rng, palms
        self.fenced, self.hard, self.trees, self.lanes, self.rear = set(), [], [], 0, 0

    def clear(self, rect, grow=PALM_CLEAR_M):
        """Whether no palm stands on a rect or within grow of it."""
        return not any(rect[0] - grow < x < rect[2] + grow and rect[1] - grow < y < rect[3] + grow for x, y in self.palms)

    def pave(self, kind, rect, region, lot=None):
        """A paved cell, which trees keep off. None where a palm stands there."""
        if not self.clear(rect):
            return None
        c = self.L.cell(kind, rect, region, lot)
        if c:
            self.hard.append(rect)
        return c

    def bound(self, kind, x0, y0, x1, y1):
        """A fence, hedge or wall on an axis-aligned parcel line, left out wherever a line already runs
        (two parcels share a line), so the dressing stands one fence there."""
        if kind == "none":
            return
        vert = abs(x1 - x0) < abs(y1 - y0)
        pos, lo, hi = (x0, min(y0, y1), max(y0, y1)) if vert else (y0, min(x0, x1), max(x0, x1))
        run = None
        for m in list(range(int(np.floor(lo)), int(np.ceil(hi)))) + [None]:
            key = (vert, int(round(pos * 2)), m)
            if m is not None and key not in self.fenced:
                self.fenced.add(key)
                run = (run[0], m + 1) if run else (m, m + 1)
            elif run:
                s0, s1 = max(run[0], lo), min(run[1], hi)
                self.L.line(kind, *((pos, s0, pos, s1) if vert else (s0, pos, s1, pos)))
                run = None

    def tree(self, x, y, r):
        """One tree for the dressing, its crown clear of paving, houses, palms and the tile's edge and
        at most brushing another crown. False where it does not fit."""
        box = (x - r, y - r, x + r, y + r)
        if min(box) < 0 or max(box) > TILE_M or not self.clear(box, 1.0) or any(
                box[0] < h[2] and box[2] > h[0] and box[1] < h[3] and box[3] > h[1] for h in self.hard):
            return False
        if any((x - tx) ** 2 + (y - ty) ** 2 < (0.9 * (r + tr)) ** 2 for tx, ty, tr in self.trees):
            return False
        self.L.cell("tree", box, "tree")
        self.trees.append((x, y, r))
        return True

    def grove(self, rect, share):
        """Single trees over a block until their crowns cover share of it, one in three beside a tree
        already standing, so a few stand as small groups."""
        rng, area, tries = self.rng, 0.0, 0
        area = sum(np.pi * t[2] ** 2 for t in self.trees if rect[0] < t[0] < rect[2] and rect[1] < t[1] < rect[3])
        while area < share * (rect[2] - rect[0]) * (rect[3] - rect[1]) and tries < 2000:
            tries += 1
            r = rng.uniform(*CROWN_M)
            near = [t for t in self.trees if rect[0] < t[0] < rect[2] and rect[1] < t[1] < rect[3]]
            if near and rng.random() < 0.33:
                tx, ty, tr = near[int(rng.integers(len(near)))]
                ang, d = rng.uniform(0, 2 * np.pi), (r + tr) * rng.uniform(0.95, 1.3)
                x, y = tx + d * np.cos(ang), ty + d * np.sin(ang)
            else:
                x, y = rng.uniform(rect[0] + r, rect[2] - r), rng.uniform(rect[1] + r, rect[3] - r)
            if rect[0] + r < x < rect[2] - r and rect[1] + r < y < rect[3] - r and self.tree(x, y, r):
                area += np.pi * r * r


def split(P, rect, acc, idx, boxes, lane, out):
    """Cuts a rect into one parcel per house: the widest, best balanced gap between the houses' boxes
    takes a straight cut, then each side again. acc is the rect's sides with a street or lane along
    them, each with the depth of its parkway and sidewalk. A leaf is (rect, acc, houses)."""
    rng = P.rng

    def lanes(axis, g0, g1):
        """Whether a cut is the block's service lane: one a block, in a wide gap of a deep piece."""
        return (not P.lanes and g1 - g0 >= LANE_GAP_M and rect[axis + 2] - rect[axis] >= LANE_DEPTH_M
                and any(e in acc for e in (("T", "B") if axis == 0 else ("L", "R"))))

    cands = []
    for axis in (0, 1):
        order = sorted(idx, key=lambda i: boxes[i][axis])
        reach = boxes[order[0]][axis + 2] if order else 0.0
        for k in range(1, len(order)):
            g0, g1 = reach, boxes[order[k]][axis]
            if g1 - g0 >= 1.5:
                long_side = (rect[2] - rect[0] >= rect[3] - rect[1]) == (axis == 0)
                score = (g1 - g0) * (0.6 + min(k, len(order) - k) / len(order)) * (1.3 if long_side else 1.0)
                if lanes(axis, g0, g1):
                    score *= 1.5
                cands.append((score * rng.uniform(0.85, 1.18), axis, g0, g1, order[:k], order[k:]))
            reach = max(reach, boxes[order[k]][axis + 2])
    if not cands:
        out.append((rect, acc, idx))
        return
    _, axis, g0, g1, low, high = max(cands, key=lambda c: c[0])
    lo_side, hi_side = ("L", "R") if axis == 0 else ("T", "B")
    ends = ("T", "B") if axis == 0 else ("L", "R")
    a_lo, a_hi = {s: d for s, d in acc.items() if s != hi_side}, {s: d for s, d in acc.items() if s != lo_side}
    if lanes(axis, g0, g1):
        P.lanes += 1
        # A service lane along the gap, out through the sidewalk to each kerb it reaches.
        for _ in range(8):
            c = rng.uniform(g0 + 1.0 + LANE_M / 2, g1 - 1.0 - LANE_M / 2)
            e0 = rect[1 - axis] - acc.get(ends[0], 0.0)
            e1 = rect[3 - axis] + acc.get(ends[1], 0.0)
            r = (c - LANE_M / 2, e0, c + LANE_M / 2, e1) if axis == 0 else (e0, c - LANE_M / 2, e1, c + LANE_M / 2)
            if P.clear(r, 0.5):
                break
        P.L.cell(lane, r, "lane")
        P.hard.append(r)
        cut_lo, cut_hi = c - LANE_M / 2, c + LANE_M / 2
        a_lo[hi_side] = a_hi[lo_side] = 0.0
    else:
        cut_lo = cut_hi = g0 + (g1 - g0) * rng.uniform(0.3, 0.7)
    r_lo, r_hi = list(rect), list(rect)
    r_lo[axis + 2], r_hi[axis] = cut_lo, cut_hi
    split(P, tuple(r_lo), a_lo, low, boxes, lane, out)
    split(P, tuple(r_hi), a_hi, high, boxes, lane, out)


def parcel(P, rect, acc, idx, boxes):
    """One house's parcel: lawn, walk, driveway and pad, shrub beds, back yard and its bounds. The
    ground the house does not need is cut off as plots."""
    rng, L = P.rng, P.L
    if not idx:
        vacant(P, rect, acc)
        return
    lot = idx[0] if len(idx) == 1 else None
    house = [min(boxes[i][0] for i in idx), min(boxes[i][1] for i in idx),
             max(boxes[i][2] for i in idx), max(boxes[i][3] for i in idx)]
    # The house fronts the nearest side with a street or lane; with none it is a rear house.
    front = min(acc or "TBLR", key=lambda s: G._side_local(s, rect, house)[2])
    ring = acc.get(front, 0.0)
    P.rear += not acc
    a0, a1, _, depth = G._side_local(front, rect, rect)
    h0, h1, hd0, hd1 = G._side_local(front, rect, house)
    back = {"T": "B", "B": "T", "L": "R", "R": "L"}[front]

    def at(al0, al1, d0, d1):
        return G._side_rect(front, rect, al0, al1, d0, d1)

    if h0 - a0 > 14.0:
        cut = h0 - rng.uniform(4.0, 8.0)
        vacant(P, at(a0, cut, 0.0, depth), {s: d for s, d in acc.items() if s in (front, back)})
        a0 = cut
    if a1 - h1 > 14.0:
        cut = h1 + rng.uniform(4.0, 8.0)
        vacant(P, at(cut, a1, 0.0, depth), {s: d for s, d in acc.items() if s in (front, back)})
        a1 = cut
    if depth - hd1 > 22.0:
        cut = hd1 + rng.uniform(10.0, 16.0)
        vacant(P, at(a0, a1, cut, depth), {s: d for s, d in acc.items() if s == back})
        depth = cut

    L.cell(G._pick(rng, LAWNS), at(a0, a1, 0.0, depth), "lawn", lot)
    P.hard.append(house)
    dy = hd0 + 0.45 * (hd1 - hd0)
    yard = G._pick(rng, YARDS)
    L.cell(G._pick(rng, LAWNS) if yard == "plot" else yard, at(a0, a1, dy, depth), "yard", lot)

    # The driveway, down the wider side past the house to a garage pad; a walk from the door.
    drive = None
    for left in sorted((True, False), key=lambda s: -(h0 - a0 if s else a1 - h1)):
        gap = h0 - a0 if left else a1 - h1
        end = min(hd1 + rng.uniform(1.0, 5.0), depth - 1.0) if gap >= 3.4 else hd0 - 1.0
        if end < 5.0 or front not in acc:
            continue
        d = (a0 + 0.6, a0 + 3.4) if left else (a1 - 3.4, a1 - 0.6)
        if not P.clear(at(d[0], d[1], -ring, end)):
            continue
        kind = G._pick(rng, DRIVES)
        if kind == "ribbon":
            L.cell("lawn", at(d[0], d[1], 0.0, end), "drive", lot)
            L.cell("concrete", at(d[0], d[1], -ring, 0.0), "drive", lot)
            for s in (d[0] + 0.4, d[1] - 1.1):
                L.cell("concrete", at(s, s + 0.7, 0.0, end), "drive", lot)
        else:
            L.cell(kind, at(d[0], d[1], -ring, end), "drive", lot)
        P.hard.append(at(d[0], d[1], 0.0, end))
        drive = d
        if gap >= 3.4 and depth - end >= 4.0:
            pad = (d[0], min(d[0] + 5.4, a1 - 0.6)) if left else (max(d[1] - 5.4, a0 + 0.6), d[1])
            P.pave("concrete", at(pad[0], pad[1], end, min(end + 5.5, depth - 0.6)), "pad", lot)
        break
    walk = None
    if hd0 > 1.0:
        for _ in range(4):
            x = (h0 + h1) / 2 + rng.uniform(-0.25, 0.25) * (h1 - h0)
            if drive and drive[0] - 1.0 < x < drive[1] + 1.0:
                continue
            if P.pave("flagstone" if rng.random() < 0.2 else "sidewalk", at(x - 0.6, x + 0.6, 0.0, hd0), "path", lot):
                walk = x
                break
    if hd0 > 2.5 and rng.random() < 0.65:
        for s0, s1 in ((h0, walk - 0.9), (walk + 0.9, h1)) if walk else ((h0, h1),):
            L.cell("shrub", at(s0, s1, hd0 - 1.1, hd0), "bed", lot)
    if depth - hd1 > 6.0 and rng.random() < 0.5:
        w = (h1 - h0) * rng.uniform(0.4, 0.8)
        s = rng.uniform(h0, h1 - w)
        P.pave("flagstone" if rng.random() < 0.6 else "concrete", at(s, s + w, hd1, hd1 + rng.uniform(2.5, 4.0)), "patio", lot)
    if yard == "plot" and depth - hd1 > 8.0:
        # A vegetable patch across the rear of the yard: rows 1 m wide on a 1.7 m pitch.
        w = (a1 - a0 - 2.0) * rng.uniform(0.4, 0.9)
        s = rng.uniform(a0 + 1.0, a1 - 1.0 - w)
        for t in np.arange(depth - 1.0 - min(6.0, (depth - hd1) * 0.5), depth - 1.9, 1.7):
            r = at(s, s + w, t, t + 1.0)
            L.cell("bed", r, "bed", lot)
            P.hard.append(r)
    if depth - hd1 > 8.0 and yard != "plot" and rng.random() < 0.3:
        r = rng.uniform(*CROWN_M)
        p = at(rng.uniform(a0 + r, a1 - r), 0.0, rng.uniform(hd1 + r + 1.0, max(depth - r, hd1 + r + 1.1)), 0.0)
        P.tree(p[0], p[1], r)
    if hd0 > 9.0 and rng.random() < 0.2:
        r = rng.uniform(CROWN_M[0], 3.2)
        p = at(rng.uniform(a0 + r, a1 - r), 0.0, rng.uniform(r + 0.5, hd0 - r - 1.0), 0.0)
        P.tree(p[0], p[1], r)

    # The back yard's bounds from the fence return to the rear line, and now and then a front hedge.
    kind = G._pick(rng, BOUNDS)
    for r in (at(a0, a0, dy, depth), at(a1, a1, dy, depth), at(a0, a1, depth, depth), at(a0, a1, dy, dy)):
        P.bound(kind, *r)
    if ring and rng.random() < 0.2:
        gaps = sorted(g for g in ((drive[0] - 0.3, drive[1] + 0.3) if drive else None,
                                  (walk - 0.9, walk + 0.9) if walk else None) if g)
        pos = a0
        for g0, g1 in gaps + [(a1, a1)]:
            P.bound("hedge" if kind == "none" else kind, *at(pos, g0, 0.4, 0.4))
            pos = g1


def vacant(P, rect, acc):
    """Ground no house holds: cut 14 to 24 m wide along its longer side, each piece an orchard, garden
    plots, a lawn with a tree or a vacant lot."""
    rng, L = P.rng, P.L
    x0, y0, x1, y1 = rect
    along_x = x1 - x0 >= y1 - y0
    if min(x1 - x0, y1 - y0) < 1.0:
        return
    if max(x1 - x0, y1 - y0) > 30.0:
        for s0, s1, _ in G._cuts(rng, x0 if along_x else y0, x1 if along_x else y1, [], (14.0, 24.0)):
            vacant(P, (s0, y0, s1, y1) if along_x else (x0, s0, x1, s1), acc)
        return
    use = G._pick(rng, VACANT) if min(x1 - x0, y1 - y0) >= 8.0 else "lawn"
    if use == "orchard":
        L.cell("orchard", rect, "plot")
        pitch = rng.uniform(4.6, 5.6)
        for ty in np.arange(y0 + pitch / 2, y1 - 1.5, pitch):
            for tx in np.arange(x0 + pitch / 2, x1 - 1.5, pitch):
                if P.clear((tx, ty, tx, ty), 2.5):
                    P.tree(tx, ty, rng.uniform(*CITRUS_M))
    elif use == "plots":
        L.cell("dirt", rect, "plot")
        rows_x = rng.random() < 0.5
        for t in np.arange((y0 if rows_x else x0) + 1.2, (y1 if rows_x else x1) - 2.0, 1.8):
            r = (x0 + 1.2, t, x1 - 1.2, t + 1.0) if rows_x else (t, y0 + 1.2, t + 1.0, y1 - 1.2)
            L.cell("bed" if rng.random() < 0.8 else "shrub", r, "bed")
        P.hard.append(rect)
    elif use == "lawn":
        L.cell(G._pick(rng, LAWNS), rect, "plot")
        if min(x1 - x0, y1 - y0) >= 10.0 and rng.random() < 0.5:
            r = rng.uniform(*CROWN_M)
            P.tree(rng.uniform(x0 + r, x1 - r), rng.uniform(y0 + r, y1 - r), r)
    else:
        L.cell("dirt" if rng.random() < 0.4 else "lawn_dry", rect, "plot")
        a, b = ((x0, y0), (x1, y1)) if rng.random() < 0.5 else ((x0, y1), (x1, y0))
        L.paths.append([a, ((x0 + x1) / 2 + rng.uniform(-3, 3), (y0 + y1) / 2 + rng.uniform(-3, 3)), b])
    kind = G._pick(rng, BOUNDS)
    if rng.random() < 0.7:
        for r in ((x0, y0, x1, y0), (x0, y1, x1, y1), (x0, y0, x0, y1), (x1, y0, x1, y1)):
            # A plot stays open toward its street or lane.
            side = {(x0, y0, x1, y0): "T", (x0, y1, x1, y1): "B", (x0, y0, x0, y1): "L", (x1, y0, x1, y1): "R"}[r]
            if side not in acc:
                P.bound(kind, *r)


def block(P, rect, kerbs, idx, boxes, lane, canopy):
    """A block between kerbs: the parkway and the sidewalk along each kerb, the parcels, then the trees
    that bring its crowns to the paint's share."""
    x0, y0, x1, y1 = rect
    for depth0, depth1, kind, region in ((0.0, PARK_M, "verge", "verge"), (PARK_M, FRONT_M, "sidewalk", "sidewalk")):
        for s in kerbs:
            a0, a1, _, _ = G._side_local(s, rect, rect)
            P.L.cell(kind, G._side_rect(s, rect, a0, a1, depth0, depth1), region)
            P.hard.append(G._side_rect(s, rect, a0, a1, 0.0, FRONT_M))
    inner = (x0 + (FRONT_M if "L" in kerbs else 0.0), y0 + (FRONT_M if "T" in kerbs else 0.0),
             x1 - (FRONT_M if "R" in kerbs else 0.0), y1 - (FRONT_M if "B" in kerbs else 0.0))
    leaves = []
    split(P, inner, {s: FRONT_M for s in kerbs}, idx, boxes, lane, leaves)
    for r, acc, houses in leaves:
        parcel(P, r, acc, houses, boxes)
    P.grove(inner, canopy)


def regions(paint, boxes):
    """A paint's blocks as (rect, kerb sides) in image metres, the rects of the streets no band holds
    (the ending street's two halves, then the stub), and the sand's side. A square paint is one block inside its street cross. A transition paint is a main
    block between its two through streets and its ending street (which lies on the tile's edge, half
    on each side), and past the inner street a row of lots as deep as its houses need, cut in two by
    the paint's street stub, with the sand beyond the row."""
    streets = paint["streets"]
    fams = [s["family"] for s in streets]
    if sorted(fams) == ["u", "v"]:
        su, sv = streets[fams.index("u")], streets[fams.index("v")]
        assert su["centre"] == 0.0 and sv["centre"] == 0.0, "a square paint's streets lie on the tile's edges"
        return [((su["half"] * TILE_M, sv["half"] * TILE_M, (1 - su["half"]) * TILE_M, (1 - sv["half"]) * TILE_M), "TBLR")], [], None
    assert fams[0] == fams[1] and len(paint["ending_streets"]) == 1, "two through streets and one ending street"
    across_u = fams[0] == "u"
    edge = min(streets, key=lambda s: min(s["centre"], 1 - s["centre"]))
    inner = next(s for s in streets if s is not edge)
    end = paint["ending_streets"][0]
    high = edge["centre"] > 0.5
    kerb = (inner["centre"] + (-inner["half"] if high else inner["half"])) * TILE_M
    reach = OUTER_M
    for b in boxes:
        lo, hi = (b[0], b[2]) if across_u else (b[1], b[3])
        if ((lo + hi) / 2 < kerb) == high:
            reach = max(reach, (kerb - lo if high else hi - kerb) + 3.0)
    # The floor's own sand past the row, short of the tile's edge by twice the fade.
    far = reach + max(min(APRON_M, (kerb if high else TILE_M - kerb) - reach - 2 * SAND_FADE_M), 0.0)
    if high:
        main = ((inner["centre"] + inner["half"]) * TILE_M, (edge["centre"] - edge["half"]) * TILE_M)
        outer, apron, sand = (kerb - reach, kerb), (kerb - far, kerb - reach), (0.0, kerb - far)
        street = (inner["centre"] * TILE_M, TILE_M)
    else:
        main = ((edge["centre"] + edge["half"]) * TILE_M, (inner["centre"] - inner["half"]) * TILE_M)
        outer, apron, sand = (kerb, kerb + reach), (kerb + reach, kerb + far), (kerb + far, TILE_M)
        street = (0.0, inner["centre"] * TILE_M)
    b0, b1 = (end["centre"] + end["half"]) % 1.0 * TILE_M, (end["centre"] - end["half"]) % 1.0 * TILE_M
    centre = end["centre"] * TILE_M
    stub = (centre - STUB_M[1], centre - STUB_M[0]) if end["centre"] > 0.5 else (centre + STUB_M[0], centre + STUB_M[1])

    def rect(a, b):
        return (a[0], b[0], a[1], b[1]) if across_u else (b[0], a[0], b[1], a[1])

    side = ("R" if high else "L") if across_u else ("B" if high else "T")
    extra = [rect(street, (0.0, b0)), rect(street, (b1, TILE_M)), rect(outer, stub)]
    blocks = [(rect(main, (b0, b1)), "TBLR"), (rect(outer, (0.0, stub[0])), side + ("B" if across_u else "R")),
              (rect(outer, (stub[1], TILE_M)), side + ("T" if across_u else "L"))]
    return blocks, extra, (across_u, sand, high, rect(apron, (0.0, TILE_M)), rect(sand, (0.0, TILE_M)))


_WEAR = []


def wear():
    """The asphalt's shading over one tile, the same for every paint and variant and wrapped, so a
    street runs on unbroken across any tile edge: soft blotches, grain, and patched rectangles."""
    if not _WEAR:
        rng = np.random.default_rng(zlib.crc32(b"c2 streets"))
        low = A._blur(A._blur(rng.standard_normal((SIZE, SIZE)), 8), 8)
        w = 1 + 0.04 * low / low.std() + 0.018 * rng.standard_normal((SIZE, SIZE))
        for _ in range(140):
            y, x, h, b = (int(v) for v in (rng.integers(SIZE), rng.integers(SIZE), rng.integers(4, 14), rng.integers(4, 14)))
            w[np.ix_((y + np.arange(h)) % SIZE, (x + np.arange(b)) % SIZE)] *= rng.uniform(0.93, 1.05)
        _WEAR.append(w)
    return _WEAR[0]


def pave_streets(img, road, lines):
    """Paints the streets over img where road is set: worn asphalt, a gutter and a kerb line, and per
    line (vertical, centreline and half width in metres, mask) a lighter crown, tyre-darkened lanes, a
    dashed centre line, and before each street that crosses it two crosswalk lines and a stop line on
    the approach lane. Every mark is a function of the place in the tile and the paint's streets, the
    centreline of a street on the tile's edge being the edge, so every variant draws one street and
    two tiles that share a street draw its two halves alike. The dash period divides the tile."""
    c = (np.arange(SIZE) + 0.5) / PXM
    xm, ym = np.meshgrid(c, c)
    tone = np.ones((SIZE, SIZE))
    mark = np.zeros((SIZE, SIZE))
    for vertical, centre, _, mask in lines:
        s = ((xm if vertical else ym) - centre + TILE_M / 2) % TILE_M - TILE_M / 2
        t = ym if vertical else xm
        tone[mask] = (1 + 0.03 * np.exp(-(s / 0.9) ** 2) - 0.05 * np.exp(-((np.abs(s) - 2.4) / 1.0) ** 2))[mask]
        own, lines_on = mask.copy(), (np.abs(s) < DASH_HALF_M) & (t % DASH_M < DASH_M / 2)
        for v2, c2, h2, m2 in lines:
            if v2 == vertical:
                continue
            # Right-hand traffic, seen from above with +U right and +V down: a car that drives toward
            # +V keeps the low-U side, one that drives toward +U the high-V side.
            along = (t - c2 + TILE_M / 2) % TILE_M - TILE_M / 2
            d = np.abs(along) - h2
            lane = (s < -DASH_HALF_M) if vertical else (s > DASH_HALF_M)
            lines_on &= d >= DASH_CLEAR_M
            lines_on |= ((d >= WALK_AT_M[0]) & (d < WALK_AT_M[0] + 0.5)) | ((d >= WALK_AT_M[1]) & (d < WALK_AT_M[1] + 0.5))
            lines_on |= (d >= STOP_AT_M) & (d < STOP_AT_M + 0.5) & np.where(along < 0, lane, ~lane & (np.abs(s) > DASH_HALF_M))
            own &= ~m2
        mark[own & lines_on] = MARK
    grow = np.zeros((SIZE, SIZE), bool)
    for d in (-2, -1, 1, 2):
        grow |= np.roll(~road, d, 0) | np.roll(~road, d, 1)
    kerb = ~road & (np.roll(road, 1, 0) | np.roll(road, -1, 0) | np.roll(road, 1, 1) | np.roll(road, -1, 1))
    asphalt = unit("asphalt") * (wear() * tone * np.where(grow, GUTTER, 1.0))[..., None]
    asphalt = asphalt * (1 - mark[..., None]) + np.array(PAINT) * mark[..., None]
    img[road] = asphalt[road]
    img[kerb] = unit("sidewalk") * 1.04


def generate(doc, name, n):
    """One variant: the image (uint8, RGB, or RGBA where the paint is kept somewhere), its layout and
    the raster of lots and streets."""
    paint, lots = doc["paints"][name], doc["templates"][name]["lots"]
    rng = np.random.default_rng([zlib.crc32(name.encode()), n])
    boxes = [G._bbox(lot, (0, 0), TILE_M) for lot in lots]
    P = Plan(rng, [(u * TILE_M, v * TILE_M) for u, v in doc["templates"][name]["palms"]])
    blocks, extra, sand = regions(paint, boxes)
    lane = G._pick(rng, (("asphalt", 0.4), ("concrete", 0.25), ("gravel", 0.2), ("dirt", 0.15)))
    for rect, kerbs in blocks:
        P.lanes = 0
        inside = [i for i, b in enumerate(boxes) if rect[0] < (b[0] + b[2]) / 2 < rect[2] and rect[1] < (b[1] + b[3]) / 2 < rect[3]]
        block(P, rect, kerbs, inside, boxes, lane, CROWN_SHARE.get(name, CROWN_SHARE_TRANS))
    L = P.L
    if sand:
        L.cell("sand", sand[3], "sand")
        L.cell("sand", sand[4], "keep")
    for r in extra:
        L.cell("asphalt", r, "street")

    # The cells and paths through c5_ground's painter; the lines, the shadows and the streets are drawn here.
    flat = G.Layout()
    flat.cells, flat.paths = [c for c in L.cells if c["kind"] != "tree"], L.paths
    img = G.paint_floor(flat, rng, (SIZE, SIZE), PXM, unit, pattern)
    yy, xx = np.mgrid[0:SIZE, 0:SIZE] + 0.5
    for x, y in P.palms:
        img[(xx - x * PXM) ** 2 + (yy - y * PXM) ** 2 < (0.8 * PXM) ** 2] = unit("dirt")
    for kind, a0, b0, a1, b1 in L.lines:
        half = 2 if kind == "hedge" else 1
        x0, x1, y0, y1 = (int(round(v * PXM)) for v in (min(a0, a1), max(a0, a1), min(b0, b1), max(b0, b1)))
        s = np.s_[max(y0 - half, 0):y1 + half, max(x0 - half, 0):x1 + half]
        if kind == "hedge":
            img[s] = np.array(HEDGE) * (1 + 0.14 * rng.standard_normal(img[s].shape[:2]))[..., None]
        else:
            img[s] *= FENCE if kind == "fence" else WALL
    if sand:
        # Dry tufts over the floor's own sand, as the paint's sand is mottled.
        x0, y0, x1, y1 = (int(round(v * PXM)) for v in sand[3])
        tuft = A._blur(A._blur(rng.standard_normal((SIZE, SIZE)), 2), 2)
        own = np.zeros((SIZE, SIZE), bool)
        own[y0:y1, x0:x1] = True
        img[own & (tuft > 0.8 * tuft.std())] = unit("lawn_dry") * 0.95
    # The shadows: each lot's hull swept along the shadow's way by its height, and a soft round one
    # under the middle of each tree's crown.
    cast = np.zeros((SIZE, SIZE), bool)
    for lot in lots:
        reach = lot["h"] * SHADOW_LEN * PXM
        for t in np.linspace(0.0, 1.0, int(reach) + 2):
            for poly in lot["poly"]:
                G._fill_convex(cast, [(poly[i] * SIZE + SHADOW_DIR[0] * reach * t, poly[i + 1] * SIZE + SHADOW_DIR[1] * reach * t)
                                      for i in range(0, len(poly), 2)])
    w = A._blur(cast.astype(float), 1)[..., None]
    img = img * (1 - w) + img * HOUSE_SHADE * w
    lit = np.ones((SIZE, SIZE))
    for c in L.cells:
        if c["kind"] == "tree":
            x0, y0, x1, y1 = (v * PXM for v in c["rect"])
            d = np.hypot(xx - (x0 + x1) / 2, yy - (y0 + y1) / 2) / (TREE_SHADE_R * (x1 - x0) / 2)
            lit = np.minimum(lit, 1 - (1 - TREE_SHADE) * np.clip(1 - d * d, 0.0, 1.0))
    img = img * lit[..., None]

    # The streets, over everything, so no variant's shadow or apron changes them: the bands, then the
    # ending street and the stub. A band that touches the tile's edge is one side of a street the next
    # tile holds the rest of, so its centreline is the edge and its half width its reach from the edge.
    road = np.zeros((SIZE, SIZE), bool)
    lines = []
    for st in paint["streets"]:
        mask = G.street_mask([st], (0, 0))
        off = min(st["centre"], 1 - st["centre"])
        on_edge = off <= st["half"] + 1e-6
        lines.append((st["family"] == "u", 0.0 if on_edge else st["centre"] * TILE_M, ((off if on_edge else 0.0) + st["half"]) * TILE_M, mask))
        road |= mask
    for i, r in enumerate(extra):
        mask = np.zeros((SIZE, SIZE), bool)
        mask[int(round(r[1] * PXM)):int(round(r[3] * PXM)), int(round(r[0] * PXM)):int(round(r[2] * PXM))] = True
        if i < 2:
            end = paint["ending_streets"][0]
            lines.append((end["family"] == "u", end["centre"] * TILE_M, end["half"] * TILE_M, mask & ~road))
        road |= mask
    pave_streets(img, road, lines)
    rgb = np.clip(np.round(img), 0, 255).astype(np.uint8)

    blocked = G.lot_mask(lots, (0, 0)) | road
    for c in L.cells:
        if c["kind"] == "tree":
            x0, y0, x1, y1 = (int(round(v * PXM)) for v in c["rect"])
            assert not blocked[y0:y1, x0:x1].any(), "a tree's crown box lies on a house or a street"
    if sand:
        # The kept paint: the sand past a ragged line that meets the tile's edges at one place in
        # every variant, faded in over SAND_FADE_M.
        across_u, span, high = sand[:3]
        t = (np.arange(SIZE) + 0.5) / SIZE
        wave = sum(a * np.sin(2 * np.pi * (f * t + rng.random())) for a, f in ((1.3, 3), (0.9, 7), (0.5, 13))) * np.sin(np.pi * t)
        line = (span[1] if high else span[0]) + wave
        c = (np.arange(SIZE) + 0.5) / PXM
        kept = (c[None, :] < line[:, None]) if high else (c[None, :] > line[:, None])
        kept = kept if across_u else kept.T
        wide = int(round(SAND_FADE_M * PXM / 2))
        alpha = 1 - A._blur(A._blur(kept.astype(float), wide), wide)
        rgb = np.dstack([rgb, np.clip(np.round(alpha * 255), 0, 255).astype(np.uint8)])
        blocked |= kept
    return dict(img=rgb, L=L, blocked=blocked, rear=P.rear)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--out", default=OUT, help="output folder")
    args = ap.parse_args()
    with open(LAYOUT, encoding="utf-8") as f:
        doc = json.load(f)
    assert doc["conventions"]["tile_m"] == TILE_M, "the layout's repeat"
    os.makedirs(args.out, exist_ok=True)
    index = {}
    for name, count in COMBOS:
        files = []
        for n in range(count):
            g = generate(doc, name, n)
            stem = "%s-%s-%d" % (name, name, n)
            G.write_png(os.path.join(args.out, stem + ".png.bin"), g["img"])
            G.write_layout(os.path.join(args.out, stem + ".json"), name, name, n, g["L"],
                           lambda a, b: [round(a / TILE_M, 5), round(b / TILE_M, 5)], g["blocked"], PXM,
                           about="C2 suburb floor layout, %s paint, variant %d, written by CSVM/data/city_models/"
                                 "c2_ground.py from ground_layout.json; regenerate with that script, never edit by "
                                 "hand." % (name, n), conventions=CONVENTIONS)
            files.append(stem + ".png.bin")
            free = ~g["blocked"]
            rgb = g["img"][..., :3].astype(float)
            regions_ = [c["region"] for c in g["L"].cells]
            print("%s  free floor %.2f of the tile, mean rgb %s luma %.1f  cells %d (lane %d, drive %d, tree %d, rear houses %d)  lines %d"
                  % (stem, free.mean(), rgb[free].mean(0).round(0), A.luma(rgb)[free].mean(), len(regions_),
                     regions_.count("lane"), regions_.count("drive"), regions_.count("tree"), g["rear"], len(g["L"].lines)))
        index["%s-%s" % (name, name)] = dict(paint=name, set=name, variants=count, files=files)
    G.write_json(os.path.join(args.out, "index.json"), dict(
        about="C2 suburb floor variants per residential paint, written by CSVM/data/city_models/c2_ground.py. Each "
              "file is a 512 x 512 sRGB PNG covering one 128 m tile in the template's UV, +U right, +V down; it paints "
              "the streets too (streets), lot texels are don't-care, and a transparent texel keeps the paint. Beside each <name>.png.bin is "
              "<name>.json, its layout.",
        lamp_pools=False, streets=True, combinations=index))


if __name__ == "__main__":
    main()
