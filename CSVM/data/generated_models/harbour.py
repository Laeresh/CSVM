"""The generated harbour's models, a 1930s cargo port: a concrete quay and a timber finger pier as a kit of
pieces the placer sets in rows, and a transit shed, a portal crane, an oil tank and a tramp steamer, each a
destructible with a wreck and a far stand-in.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species harbour, its lines
starting SETPIECES: the bake, the export and the render cells are setpieces.py's, on this module's tables.
The node contract is there too.

Frames, metres, Y up. A quay bay runs along X with its deck at y = 0 and the sea toward -Z. Its landward edge
is z = 0, where the level yard begins, and its deck reaches QUAY_DEEP out over the ground quad that falls to
the sea bed. A pier piece runs along X with its deck at y = 0. The yard's street and siding run along X too, their
foot on the gravel at y = 0. The shed, the crane and the tank stand on their foot; the crane's jib reaches
toward -Z. The steamer's y = 0 is her waterline and her bow points along +X.
The sea lies DECK under the deck and its bed BED under it.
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
from model_kit import (V, Mesh, Model, beam, box, col_box, col_cyl, cylinder, door, moved, obox, poly, put,  # noqa: E402
                       rot, scatter, slab, window)

UP = K.UP
PLATE = "rusty_metal_sheet"
S.MATS += [
    ("quay_deck", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.50, 0.48, 0.43), 0.82),
    ("quay_deck_2", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.45, 0.43, 0.38), 0.78),
    ("quay_deck_3", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.54, 0.52, 0.47), 0.85),
    ("quay_face", "wood_textured_concrete", 1.8, (0.50, 0.54, 0.53), None, 0.0),
    ("weed", "dirty_concrete", 3.0, (0.30, 0.36, 0.22), None, 0.0),
    ("creosote", "weathered_planks", 2.0, (0.40, 0.35, 0.31), None, 0.0),
    ("hull_black", PLATE, 2.0, (1.0, 1.0, 1.0), (0.13, 0.13, 0.14), 0.86),
    ("boot_red", PLATE, 2.0, (1.0, 1.0, 1.0), (0.45, 0.15, 0.10), 0.85),
    ("ship_white", PLATE, 2.0, (1.0, 1.0, 1.0), (0.82, 0.81, 0.76), 0.9),
    ("ship_buff", PLATE, 2.0, (1.0, 1.0, 1.0), (0.70, 0.56, 0.36), 0.95),
    ("funnel_blue", PLATE, 2.0, (1.0, 1.0, 1.0), (0.15, 0.25, 0.38), 0.9),
    ("varnish", "weathered_planks", 2.0, (1.0, 1.0, 1.0), (0.42, 0.25, 0.13), 0.6),
    ("tarp", "dirty_concrete", 3.0, (1.0, 1.0, 1.0), (0.27, 0.30, 0.22), 0.9),
    # A shed's roof at a texel of 4 cm: the photo's corrugation at its own 7 cm would alias into broad bands.
    ("roof_iron", "rusty_corrugated_iron", 6.0, (1.0, 1.0, 1.0), (0.36, 0.20, 0.15), 0.55),
    ("tank_silver", PLATE, 2.0, (1.0, 1.0, 1.0), (0.66, 0.67, 0.65), 0.95),
    ("crane_paint", PLATE, 2.0, (1.0, 1.0, 1.0), (0.30, 0.38, 0.38), 0.86),
    ("rust_brown", "rusty_metal_02", 1.0, (0.80, 0.80, 0.80), (0.22, 0.125, 0.085), 0.93),
    ("letters_shed", ("trim_white", ("TRANSIT SHED",), (0.06, 0.07, 0.08)), None, (1.0, 1.0, 1.0), None, 0.0),
]
S.M.clear()
S.M.update({name: i for i, (name, *_) in enumerate(S.MATS)})
M = S.M
CH, GL, ST, TM, CO, BRK = M["char"], M["glass"], M["steel"], M["timber"], M["concrete"], M["brick"]
QD, CR, RU, WH, HB, CP = M["quay_deck"], M["creosote"], M["rust_brown"], M["ship_white"], M["hull_black"], M["crane_paint"]
K.configure([t for _, _, t, *_ in S.MATS], CH)
S.STAINED += ("quay_face", "hull_black", "ship_white", "tank_silver", "crane_paint")
A.GLYPHS.update({
    "T": "11111 00100 00100 00100 00100 00100 00100", "N": "10001 11001 10101 10011 10001 10001 10001",
    "S": "01111 10000 10000 01110 00001 00001 11110", "I": "01110 00100 00100 00100 00100 00100 01110",
    "E": "11111 10000 10000 11110 10000 10000 11111", "D": "11110 10001 10001 10001 10001 10001 11110",
})

# ---- the kit's numbers

# The deck over the sea and over its bed; a quay bay's length and reach; a pier bay's length and half width; the
# head's length.
DECK, BED = 5.0, 13.0
QUAY_BAY, QUAY_DEEP = 32.0, 64.0
PIER_BAY, PIER_HALF, PIER_HEAD = 32.0, 18.0, 16.0
# Half the street's width, kerbs included.
STREET_HALF = 5.5
# The crane's rails, metres in from the quay's face, and its gauge.
CRANE_FRONT, GAUGE = 3.0, 10.0
SEA = -DECK


def bollard(m, x, y, z):
    """A cast mooring bollard on a deck."""
    cylinder(m, x, z, 0.3, y, y + 0.12, 8, ST, top=ST)
    cylinder(m, x, z, 0.17, y + 0.12, y + 0.5, 8, ST)
    cylinder(m, x, z, 0.27, y + 0.5, y + 0.68, 8, ST, top=ST, bottom=ST)


def rail_strip(m, x0, x1, z, y=0.0, w=0.09):
    """A rail set flush in paving, in the dark groove its wheels' flanges run in."""
    poly(m, [(x0, y + 0.010, z - 0.17), (x1, y + 0.010, z - 0.17), (x1, y + 0.010, z + 0.17), (x0, y + 0.010, z + 0.17)], M["cinder"], UP)
    box(m, x0, x1, y, y + 0.035, z - w, z + w, ST)


def open_rail(m, p, q, k, h=1.0, gap=2.0, t=0.05):
    """A ship's open rail: stanchions and three bars."""
    p, q = V(p), V(q)
    n = max(1, int(round(np.linalg.norm(q - p) / gap)))
    for i in range(n + 1):
        a = p + (q - p) * i / n
        beam(m, a, a + UP * h, k, t)
    for y in (h, h * 0.66, h * 0.33):
        beam(m, p + UP * y, q + UP * y, k, t * 0.8)


def slabs(m, rng, x0, x1, z0, z1, y, deep):
    """Concrete cast in slabs 8 m along and deep across, a joint between each two. Each slab takes its own cut of the
    photo and one of three shades, so no pattern runs across the paving."""
    for x in np.arange(x0, x1, 8.0):
        for b in np.arange(z1, z0 - 1.2, -deep):
            a = max(b - deep, z0)
            if b - a < 0.1:
                continue
            cast = Mesh()
            poly(cast, [(x + 0.03, y, a + 0.03), (x + 7.97, y, a + 0.03), (x + 7.97, y, b - 0.03), (x + 0.03, y, b - 0.03)],
                 (QD, QD, M["quay_deck_2"], M["quay_deck_3"])[int(rng.integers(4))], UP)
            pts, uvs, k = cast.faces[0]
            du, dv, turn = rng.uniform(0, 1), rng.uniform(0, 1), rng.uniform() < 0.5
            m.faces.append((pts, [((v if turn else u) + du, (u if turn else v) + dv) for u, v in uvs], k))


# ---- the quay, the pier and the yard behind them: landmarks, no wreck

def quay_bay():
    """32 m of quay: a paved deck with two flush sidings and the crane's rails, a concrete face with a coping, timber
    fender piles between two walings, a ladder and two bollards. The sides are closed, so any bay may end a row."""
    rng = S.seeded("quay_bay")
    md = Model()
    n, f = md.near, md.far
    hx, face = QUAY_BAY / 2, -QUAY_DEEP
    for m in (n, f):
        # The face in three courses: dry concrete, the weed between the tides, and the bed's foot.
        for y0, y1, k in ((SEA + 0.5, -0.6, M["quay_face"]), (SEA - 1.0, SEA + 0.5, M["weed"]), (-BED - 1.0, SEA - 1.0, M["wet"])):
            box(m, -hx, hx, y0, y1, face, 0.0, k, top=False)
    # The deck in cast slabs behind the coping, their joints open.
    poly(n, [(-hx, -0.02, face + 1.2), (hx, -0.02, face + 1.2), (hx, -0.02, 0.0), (-hx, -0.02, 0.0)], M["cinder"], UP)
    slabs(n, rng, -hx, hx, face + 1.2, 0.0, 0.0, 8.0)
    for x in np.arange(-hx, hx, 4.0):
        box(n, x + 0.02, x + 3.98, -0.6, 0.18, face - 0.15, face + 1.2, M["quay_deck_3"], bottom=True)
    for z in (face + CRANE_FRONT, face + CRANE_FRONT + GAUGE):
        rail_strip(n, -hx, hx, z, w=0.07)
    for mid in (-46.0, -40.5):
        for s in (-1, 1):
            rail_strip(n, -hx, hx, mid + s * 0.7525, w=0.05)
    # Fenders: a pile every 4 m down past the low water, held by two walings.
    for x in np.arange(-hx + 2.0, hx, 4.0):
        box(n, x - 0.2, x + 0.2, SEA - 2.0, -0.35, face - 0.75, face - 0.35, CR, bottom=True)
    for y in (-1.3, SEA + 0.9):
        box(n, -hx, hx, y - 0.2, y + 0.2, face - 0.35, face, CR, bottom=True)
    for x in (-8.0, 8.0):
        bollard(n, x, 0.18, face + 0.6)
    for s in (-1, 1):
        beam(n, (s * 0.28, SEA - 1.0, face - 0.25), (s * 0.28, 0.1, face - 0.25), RU, 0.07)
    for y in np.arange(SEA - 0.8, 0.0, 0.4):
        beam(n, (-0.28, y, face - 0.25), (0.28, y, face - 0.25), RU, 0.05)
    poly(f, [(-hx, 0.0, face), (hx, 0.0, face), (hx, 0.0, 0.0), (-hx, 0.0, 0.0)], QD, UP)
    box(f, -hx, hx, -0.6, 0.18, face - 0.15, face + 1.2, M["quay_deck_3"])
    box(f, -hx, hx, SEA - 2.0, -1.0, face - 0.5, face - 0.1, CR, top=True)
    for mid in (-46.0, -40.5, face + CRANE_FRONT + GAUGE / 2):
        poly(f, [(-hx, 0.02, mid - 0.9), (hx, 0.02, mid - 0.9), (hx, 0.02, mid + 0.9), (-hx, 0.02, mid + 0.9)], M["wet"], UP)
    md.cols.append(col_box(-hx, hx, -BED - 1.0, 0.0, face, 0.0))
    return md


def yard_street():
    """32 m of the port's street on the yard's gravel: two rows of cast slabs between kerbs, along X, its middle at z = 0."""
    rng = S.seeded("yard_street")
    md = Model()
    n, f = md.near, md.far
    hx, hz, top = QUAY_BAY / 2, STREET_HALF, 0.08
    for m in (n, f):
        for s in (-1, 1):
            box(m, -hx, hx, -0.4, top + 0.12, *sorted((s * (hz - 0.35), s * hz)), M["quay_deck_3"])
    poly(n, [(-hx, top - 0.02, -hz), (hx, top - 0.02, -hz), (hx, top - 0.02, hz), (-hx, top - 0.02, hz)], M["cinder"], UP)
    slabs(n, rng, -hx, hx, -hz + 0.35, hz - 0.35, top, hz - 0.35)
    poly(f, [(-hx, top, -hz + 0.35), (hx, top, -hz + 0.35), (hx, top, hz - 0.35), (-hx, top, hz - 0.35)], QD, UP)
    md.cols.append(col_box(-hx, hx, -0.4, top, -hz, hz))
    return md


def yard_track():
    """32 m of siding on ballast, along X, its rails' heads 0.62 m over the yard."""
    md = Model()
    hx = QUAY_BAY / 2
    S.track(md.near, -hx, hx, spacing=0.8, ballast=M["cinder"])
    S.track(md.far, -hx, hx, ties=False, ballast=M["cinder"])
    poly(md.far, [(-hx, 0.42, -1.3), (hx, 0.42, -1.3), (hx, 0.42, 1.3), (-hx, 0.42, 1.3)], M["ties"], UP)
    md.cols.append(col_box(-hx, hx, -0.2, 0.46, -1.9, 1.9))
    return md


def buffer_stop():
    """A siding's end: a crib of old ties filled with ballast, a beam across it either way."""
    md = Model()
    n, f = md.near, md.far
    hx, hz, high = 1.1, 1.5, 1.7
    for i in range(6):
        y = 0.1 + i * 0.27
        for s in (-1, 1):
            if i % 2:
                box(n, -hx - 0.2, hx + 0.2, y, y + 0.25, *sorted((s * hz, s * (hz - 0.25))), CR, bottom=True)
            else:
                box(n, *sorted((s * hx, s * (hx - 0.25))), y, y + 0.25, -hz - 0.2, hz + 0.2, CR, bottom=True)
    box(n, -hx + 0.2, hx - 0.2, 0.0, high - 0.15, -hz + 0.2, hz - 0.2, M["cinder"])
    for m in (n, f):
        for s in (-1, 1):
            box(m, *sorted((s * hx, s * (hx + 0.22))), 1.25, 1.6, -1.3, 1.3, M["boot_red"], bottom=True)
    box(f, -hx, hx, 0.0, high, -hz, hz, CR)
    md.cols.append(col_box(-hx - 0.2, hx + 0.2, 0.0, high, -hz - 0.2, hz + 0.2))
    return md


def pier_deck(m, x0, x1, far=False):
    """A timber deck on cap beams with a stringpiece along either edge."""
    h = PIER_HALF
    box(m, x0, x1, -0.35, 0.0, -h, h, M["deck"], bottom=True)
    for s in (-1, 1):
        box(m, x0, x1, 0.0, 0.35, *sorted((s * h, s * (h - 0.4))), CR)
    if far:
        return
    # The planks' joints: a dark seam every 4 m along, and the butts between.
    for x in np.arange(x0 + 4.0, x1 - 0.1, 4.0):
        poly(m, [(x - 0.03, 0.006, -h + 0.4), (x + 0.03, 0.006, -h + 0.4), (x + 0.03, 0.006, h - 0.4), (x - 0.03, 0.006, h - 0.4)], M["cinder"], UP)


def pile_row(m, x, far=False):
    """A bent of six piles across the pier at x: the cap, a brace either way and the weed at the waterline."""
    zs = np.linspace(-PIER_HALF + 1.0, PIER_HALF - 1.0, 6 if not far else 3)
    box(m, x - 0.22, x + 0.22, -0.95, -0.35, -PIER_HALF + 0.3, PIER_HALF - 0.3, CR, bottom=True)
    for z in zs:
        if far:
            box(m, x - 0.25, x + 0.25, -BED - 1.0, -0.95, z - 0.25, z + 0.25, CR, top=False)
        else:
            cylinder(m, x, z, 0.24, SEA + 0.4, -0.95, 7, CR)
            cylinder(m, x, z, 0.27, -BED - 1.0, SEA + 0.4, 7, M["weed"])
    if not far:
        for a, b in ((zs[0], zs[2]), (zs[3], zs[5])):
            beam(m, (x + 0.3, SEA + 0.6, a), (x + 0.3, -1.0, b), CR, 0.2)
            beam(m, (x - 0.3, SEA + 0.6, b), (x - 0.3, -1.0, a), CR, 0.2)


def pier_fenders(m, x0, x1, s):
    """Fender piles along one side of the pier from x0 to x1."""
    z = s * (PIER_HALF + 0.25)
    for x in np.arange(x0 + 2.0, x1, 4.0):
        box(m, x - 0.18, x + 0.18, SEA - 2.0, 0.25, z - 0.2, z + 0.2, CR, bottom=True)
    box(m, x0, x1, SEA + 0.7, SEA + 1.05, *sorted((z - s * 0.2, z - s * 0.5)), CR, bottom=True)


def pier_bay():
    """32 m of finger pier: planks on four pile bents, fenders and bollards down both sides."""
    md = Model()
    hx = PIER_BAY / 2
    pier_deck(md.near, -hx, hx)
    pier_deck(md.far, -hx, hx, far=True)
    for x in np.arange(-hx + 4.0, hx, 8.0):
        pile_row(md.near, x)
    for x in (-8.0, 8.0):
        pile_row(md.far, x, far=True)
    for s in (-1, 1):
        pier_fenders(md.near, -hx, hx, s)
        box(md.far, -hx, hx, SEA + 0.7, -0.35, *sorted((s * PIER_HALF, s * (PIER_HALF + 0.3))), CR, bottom=True)
        for x in (-8.0, 8.0):
            bollard(md.near, x, 0.0, s * (PIER_HALF - 1.0))
    md.cols.append(col_box(-hx, hx, -0.95, 0.35, -PIER_HALF, PIER_HALF))
    for x in (-12.0, -4.0, 4.0, 12.0):
        md.cols.append(col_box(x - 0.3, x + 0.3, -BED - 1.0, -0.95, -PIER_HALF + 0.7, PIER_HALF - 0.7))
    return md


def pier_head():
    """The pier's seaward end, 16 m, its end at +X: a heavier fender wall round it, a dolphin of lashed piles off either
    corner and a white light mast."""
    md = Model()
    n, f = md.near, md.far
    hx = PIER_HEAD / 2
    pier_deck(n, -hx, hx)
    pier_deck(f, -hx, hx, far=True)
    for x in (-4.0, 4.0):
        pile_row(n, x)
    pile_row(f, 4.0, far=True)
    for s in (-1, 1):
        pier_fenders(n, -hx, hx, s)
    for m in (n, f):
        box(m, hx - 0.4, hx, 0.0, 0.35, -PIER_HALF + 0.4, PIER_HALF - 0.4, CR)
        for y in (-0.9, SEA + 0.9):
            box(m, hx, hx + 0.35, y - 0.2, y + 0.2, -PIER_HALF, PIER_HALF, CR, bottom=True)
    for z in np.arange(-PIER_HALF + 1.0, PIER_HALF, 2.0):
        box(n, hx + 0.35, hx + 0.75, SEA - 2.0, 0.6, z - 0.2, z + 0.2, CR, bottom=True)
    box(f, hx + 0.35, hx + 0.75, SEA - 2.0, 0.4, -PIER_HALF, PIER_HALF, CR)
    for s in (-1, 1):
        cx, cz = hx + 3.4, s * (PIER_HALF - 1.0)
        for a in np.arange(0, 360, 60):
            c, d = math.cos(math.radians(a)), math.sin(math.radians(a))
            beam(n, (cx + 1.3 * c, -BED - 1.0, cz + 1.3 * d), (cx + 0.32 * c, 1.0, cz + 0.32 * d), CR, 0.42)
        cylinder(n, cx, cz, 0.72, 0.1, 0.5, 8, ST)
        cylinder(f, cx, cz, 0.8, -BED - 1.0, 1.0, 6, CR, top=CR)
        md.cols.append(col_cyl(cx, cz, 0.9, -BED - 1.0, 1.0, n=6))
    # The light: a lattice mast with a lantern, its foot in a concrete block.
    x, z, top = hx - 3.0, 0.0, 8.5
    box(n, x - 1.0, x + 1.0, 0.0, 0.8, z - 1.0, z + 1.0, CO)
    for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        beam(n, (x + 0.7 * sx, 0.8, z + 0.7 * sz), (x + 0.3 * sx, top, z + 0.3 * sz), WH, 0.1)
    for y0, y1 in ((0.8, 3.0), (3.0, 5.0), (5.0, 6.8), (6.8, top)):
        a, b = (0.7 - 0.4 * (y - 0.8) / (top - 0.8) for y in (y0, y1))
        for (ax, az), (bx, bz) in (((-1, -1), (1, -1)), ((1, -1), (1, 1)), ((1, 1), (-1, 1)), ((-1, 1), (-1, -1))):
            beam(n, (x + a * ax, y0, z + a * az), (x + b * bx, y1, z + b * bz), WH, 0.06)
    cylinder(n, x, z, 0.75, top, top + 0.12, 8, WH, top=WH, bottom=WH)
    cylinder(n, x, z, 0.34, top + 0.12, top + 0.95, 8, M["lamp"])
    cylinder(n, x, z, 0.45, top + 0.95, top + 1.0, 8, WH, top=WH, cone=0.4, bottom=WH)
    cylinder(f, x, z, 0.4, 0.0, top + 1.2, 6, WH, top=WH)
    md.cols += [col_box(-hx, hx + 0.75, -0.95, 0.35, -PIER_HALF, PIER_HALF), col_cyl(x, z, 0.6, 0.0, top + 1.4, n=6)]
    for px in (-4.0, 4.0):
        md.cols.append(col_box(px - 0.3, px + 0.3, -BED - 1.0, -0.95, -PIER_HALF + 0.7, PIER_HALF - 0.7))
    return md


# ---- the transit shed

SHED = (-32.0, 32.0, -12.0, 12.0)
EAVE, RIDGE = 7.6, 11.4


def roof_truss(m, x, k, t=0.16):
    """One of the shed's steel roof trusses, across z at x."""
    hz = SHED[3]
    beam(m, (x, EAVE, -hz), (x, EAVE, hz), k, t)
    for s in (-1, 1):
        beam(m, (x, EAVE, s * hz), (x, RIDGE, 0.0), k, t)
        for i in range(1, 4):
            z = s * hz * i / 4
            y = RIDGE - (RIDGE - EAVE) * i / 4
            beam(m, (x, EAVE, z), (x, y, z), k, t * 0.7)
            beam(m, (x, EAVE, z), (x, RIDGE - (RIDGE - EAVE) * (i - 1) / 4, s * hz * (i - 1) / 4), k, t * 0.7)


def shed_shell(m):
    """The shed's walls and roof: brick gables with a coped parapet, the long walls in brick piers with tin between
    them, a tin roof and a glazed monitor along its ridge."""
    x0, x1, z0, z1 = SHED
    rise = (RIDGE - EAVE) / z1
    for s, z in ((-1, z0), (1, z1)):
        poly(m, [(x0, 0, z), (x1, 0, z), (x1, 1.3, z), (x0, 1.3, z)], BRK, (0, 0, s))
        poly(m, [(x0, 1.3, z), (x1, 1.3, z), (x1, EAVE, z), (x0, EAVE, z)], M["roof_iron"], (0, 0, s))
    for s, x in ((-1, x0), (1, x1)):
        # The gable wall runs up past the roof as a parapet.
        prof = [(0, z0 - 0.3), (0, z1 + 0.3), (EAVE + 0.7, z1 + 0.3), (RIDGE + 0.9, 1.6), (RIDGE + 0.9, -1.6), (EAVE + 0.7, z0 - 0.3)]
        poly(m, [(x, y, z) for y, z in prof], BRK, (s, 0, 0))
        poly(m, [(x - s * 0.5, y, z) for y, z in prof], BRK, (-s, 0, 0))
        for (ya, za), (yb, zb) in zip(prof[1:], prof[2:] + prof[:1]):
            poly(m, [(x + s * 0.08, ya, za), (x - s * 0.58, ya, za), (x - s * 0.58, yb, zb), (x + s * 0.08, yb, zb)],
                 M["dressed"], (0, max(ya, yb) - EAVE + 0.01 if abs(ya - yb) < 6 else 0, (za + zb) / 2))
    for s in (-1, 1):
        a, b = s * (z1 + 0.6), s * 2.6
        ya, yb = RIDGE - rise * (z1 + 0.6), RIDGE - rise * 2.6
        poly(m, [(x0 + 0.5, ya, a), (x1 - 0.5, ya, a), (x1 - 0.5, yb, b), (x0 + 0.5, yb, b)], M["roof_iron"], (0, 1, s * rise))
        # The monitor's glazed side over the roof slope, and its own roof.
        top = RIDGE + 1.9
        poly(m, [(x0 + 4, yb, b), (x1 - 4, yb, b), (x1 - 4, top, b), (x0 + 4, top, b)], GL, (0, 0, s))
        poly(m, [(x0 + 3.6, top - 0.1, s * 3.1), (x1 - 3.6, top - 0.1, s * 3.1), (x1 - 3.6, top + 0.8, 0), (x0 + 3.6, top + 0.8, 0)], M["roof_iron"], (0, 1, s * 0.3))
        for x, sx in ((x0 + 4, -1), (x1 - 4, 1)):
            poly(m, [(x, yb, 0), (x, yb, b), (x, top, b), (x, top + 0.7, 0)], M["roof_iron"], (sx, 0, 0))
        poly(m, [(x0 + 0.5, yb, b), (x0 + 4, yb, b), (x0 + 4, RIDGE, 0), (x0 + 0.5, RIDGE, 0)], M["roof_iron"], (0, 1, s * rise))
        poly(m, [(x1 - 4, yb, b), (x1 - 0.5, yb, b), (x1 - 0.5, RIDGE, 0), (x1 - 4, RIDGE, 0)], M["roof_iron"], (0, 1, s * rise))


def transit_shed():
    """A quayside cargo shed, 64 by 24 m: a sliding door in each 8 m bay on both long sides under a canopy, high
    windows between them, a glazed monitor along the ridge and the name on both gables."""
    rng = S.seeded("transit_shed")
    md = Model()
    n, f = md.near, md.far
    x0, x1, z0, z1 = SHED
    shed_shell(n)
    shed_shell(f)
    for s, z in ((-1, z0), (1, z1)):
        for i in range(9):
            x = x0 + 8.0 * i
            a, b = max(x - 0.45, x0), min(x + 0.45, x1)
            box(n, a, b, 0.0, EAVE - 0.1, *sorted((z, z + s * 0.35)), BRK)
        for i in range(8):
            c = x0 + 8.0 * i + 4.0
            # The leaf hangs from a rail over the opening; every third stands half open on the dark inside.
            shift = 2.4 if (i + (s > 0)) % 3 == 0 else 0.0
            K.face_on(n, (c, 0.0, z), (0, 0, s), -2.4, 2.4, 0.0, 4.6, M["cinder"], lift=0.02)
            obox(n, (c - s * shift, 0.05, z), (0, 0, s), -2.5, 2.5, 0.0, 4.7, 0.05, 0.16, M["door_green"])
            for u in (-1.2, 1.2):
                obox(n, (c - s * shift + u, 0.05, z), (0, 0, s), -0.06, 0.06, 0.0, 4.7, 0.16, 0.22, M["trim_brown"])
            obox(n, (c, 4.75, z), (0, 0, s), -3.4, 3.4, 0.0, 0.18, 0.02, 0.25, ST)
            window(n, (c, 6.55, z), (0, 0, s), 4.6, 1.1, ST, GL, panes=(6, 1))
            poly(f, [(c - 2.4, 0.05, z + s * 0.03), (c + 2.4, 0.05, z + s * 0.03), (c + 2.4, 4.7, z + s * 0.03), (c - 2.4, 4.7, z + s * 0.03)], M["door_green"], (0, 0, s))
            poly(f, [(c - 2.3, 6.0, z + s * 0.03), (c + 2.3, 6.0, z + s * 0.03), (c + 2.3, 7.1, z + s * 0.03), (c - 2.3, 7.1, z + s * 0.03)], GL, (0, 0, s))
        # The canopy over the doors, on brackets at the piers.
        for m in (n, f):
            a = Mesh()
            box(a, x0 + 0.3, x1 - 0.3, 0.0, 0.1, 0.0, 2.6, M["roof_iron"], bottom=True)
            put(m, a, rot(rx=8 if s > 0 else 172), (0.0, 5.55, z + s * 0.1))
        for i in range(9):
            x = min(max(x0 + 8.0 * i, x0 + 0.5), x1 - 0.5)
            beam(n, (x, 4.0, z + s * 0.35), (x, 5.2, z + s * 2.3), ST, 0.1)
    for s, x in ((-1, x0), (1, x1)):
        K.patch(n, M["letters_shed"], (x, 8.6, 0.0), (s, 0, 0), 9.6, 1.4, lift=0.05)
        K.patch(f, M["letters_shed"], (x, 8.6, 0.0), (s, 0, 0), 9.6, 1.4, lift=0.05)
        K.face_on(n, (x, 0.0, 0.0), (s, 0, 0), -2.6, 2.6, 0.0, 5.0, M["cinder"], lift=0.02)
        obox(n, (x, 0.05, 1.4 * s), (s, 0, 0), -2.7, 2.7, 0.0, 5.1, 0.05, 0.16, M["door_green"])
        obox(n, (x, 5.15, 0.0), (s, 0, 0), -4.0, 4.0, 0.0, 0.18, 0.02, 0.25, ST)
        for z in (-8.0, 8.0):
            window(n, (x, 3.6, z), (s, 0, 0), 2.4, 2.6, M["trim_white"], GL, panes=(3, 4))
            obox(n, (x, 5.0, z), (s, 0, 0), -1.5, 1.5, 0.0, 0.25, 0.0, 0.1, M["dressed"])
    # The monitor's mullions and three ridge ventilators.
    rise = (RIDGE - EAVE) / z1
    for s in (-1, 1):
        for x in np.arange(x0 + 4, x1 - 3.9, 2.0):
            beam(n, (x, RIDGE - rise * 2.6, s * 2.64), (x, RIDGE + 1.9, s * 2.64), ST, 0.08)
    for x in (-18.0, 0.0, 18.0):
        cylinder(n, x, 0.0, 0.55, RIDGE + 2.6, RIDGE + 3.5, 10, M["galvanised"])
        cylinder(n, x, 0.0, 0.85, RIDGE + 3.5, RIDGE + 3.6, 10, M["galvanised"], top=M["galvanised"], cone=0.45, bottom=M["galvanised"])
    md.cols += [col_box(x0, x1, 0.0, EAVE, z0, z1), col_box(x0, x1, EAVE, RIDGE, -6.5, 6.5), col_box(x0 + 4, x1 - 4, RIDGE, RIDGE + 2.7, -3.1, 3.1)]
    # The wreck: the gables still standing in part, the long walls down to their piers, the trusses fallen
    # across the floor, sheets of the roof over them.
    W, F = md.wreck, md.wreck_far
    A.scorch(W, SHED, s=1.12)
    for p, q, out in K.sides(SHED):
        long_side = out[2] != 0
        A.broken_wall(W, p, q, out, 4.6 if long_side else 9.5, rng, BRK, lo=0.12 if long_side else 0.3)
    for i, x in enumerate(np.linspace(x0 + 5, x1 - 5, 7)):
        t = Mesh()
        roof_truss(t, 0.0, ST)
        t = moved(t, None, (0.0, -EAVE, 0.0))
        put(W, A.lay(A.charred(t, rng, 0.4), rot(rx=rng.uniform(-9, 9), ry=rng.uniform(-16, 16), rz=rng.uniform(35, 84) * (1 if i % 2 else -1)),
                     (x, 0, rng.uniform(-1.5, 1.5)), sink=0.35))
    for i in range(9):
        slab(W, M["roof_iron"] if i % 3 else CH, rng.uniform(5, 9), rng.uniform(4, 7),
             rot(rng.uniform(-16, 16), rng.uniform(0, 90), rng.uniform(-18, 18)), (rng.uniform(x0 + 5, x1 - 5), rng.uniform(1.2, 2.4), rng.uniform(-7, 7)), t=0.08)
    for x in (-22.0, -8.0, 7.0, 21.0):
        A.heap(W, CH if x < 0 else BRK, x, rng.uniform(-5, 5), 4.2, 1.7, rng)
    md.debris += scatter(rng, (-16, 16, z0, z1), [M["tin"], TM, CH], 10, big=1.4)
    A.scorch(F, SHED, s=1.12, n=8)
    for a, b, c, d, h, k in ((x0, x0 + 0.4, z0, z1, 6.0, BRK), (x1 - 0.4, x1, z0, z1, 6.0, BRK), (x0, x1, z0, z0 + 0.4, 2.2, BRK),
                             (x0, x1, z1 - 0.4, z1, 2.2, BRK), (x0 + 4, x1 - 4, -7.0, 7.0, 1.6, CH)):
        box(F, a, b, 0.0, h, c, d, k)
        md.wreck_cols.append(col_box(a, b, 0.0, h, c, d))
    return md


# ---- the portal crane

JIB_FOOT, JIB_HEAD = (12.4, -2.4), (35.0, -18.5)


def lattice(m, p, q, a, b, k, bays, t=0.12):
    """A square lattice boom from p to q, a wide at p and b at q."""
    p, q = V(p), V(q)
    d = (q - p) / np.linalg.norm(q - p)
    side = np.cross(UP, d)
    side = side / np.linalg.norm(side) if np.linalg.norm(side) > 1e-6 else V((1.0, 0.0, 0.0))
    up = np.cross(d, side)

    def at(i, j):
        c, w = p + (q - p) * i / bays, (a + (b - a) * i / bays) / 2
        su, sv = ((-1, -1), (1, -1), (1, 1), (-1, 1))[j % 4]
        return c + side * su * w + up * sv * w
    for j in range(4):
        beam(m, at(0, j), at(bays, j), k, t)
        for i in range(bays):
            beam(m, at(i, j + i % 2), at(i + 1, j + 1 - i % 2), k, t * 0.6)
            beam(m, at(i + 1, j), at(i + 1, j + 1), k, t * 0.6)


def crane_portal(m):
    """The four-legged portal on the quay's rails, 9 m clear for the wagons under it."""
    hz = GAUGE / 2
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(m, (sx * 4.2, 1.1, sz * hz), (sx * 2.6, 9.6, sz * 3.0), CP, 0.62)
            box(m, sx * 4.2 - 1.3, sx * 4.2 + 1.3, 0.55, 1.25, sz * hz - 0.35, sz * hz + 0.35, CP, bottom=True)
            for w in (-0.8, 0.8):
                K.wheel(m, (sx * 4.2 + w, 0.42, sz * hz), 0.38, 0.22, ST, n=10)
        beam(m, (sx * 3.4, 5.4, -4.05), (sx * 3.4, 5.4, 4.05), CP, 0.3)
        beam(m, (sx * 4.0, 2.2, -4.7), (sx * 3.4, 5.4, 4.0), CP, 0.18)
        beam(m, (sx * 4.0, 2.2, 4.7), (sx * 3.4, 5.4, -4.0), CP, 0.18)
    for sz in (-1, 1):
        beam(m, (-4.2, 1.6, sz * hz), (4.2, 1.6, sz * hz), CP, 0.32)
    box(m, -3.4, 3.4, 9.4, 10.2, -3.8, 3.8, CP, bottom=True)
    cylinder(m, 0, 0, 2.4, 10.2, 10.9, 16, ST, top=ST)
    # The driver's ladder up one leg.
    for s in (-0.25, 0.25):
        beam(m, (4.75, 1.2, 4.6 + s), (3.3, 10.2, 2.7 + s), M["galvanised"], 0.06)
    for i in range(18):
        t = i / 18
        beam(m, (4.75 - 1.45 * t, 1.2 + 9.0 * t, 4.35 - 1.9 * t), (4.75 - 1.45 * t, 1.2 + 9.0 * t, 4.85 - 1.9 * t), M["galvanised"], 0.05)


def crane_top(m, jib=True):
    """What slews: the machinery house with its driver's window, the ballast behind it, the A-frame, the jib over the
    sea with its pendants, and the hook with a sling of crates."""
    k = CP
    box(m, -2.4, 2.4, 10.9, 11.4, -3.4, 5.4, ST, bottom=True)
    box(m, -2.2, 2.2, 11.4, 14.6, -1.6, 4.2, k, top=False)
    roof = Mesh()
    K.gable_roof(roof, 2.2, 14.6, 15.4, -1.6, 4.2, M["tin"], 0.25)
    for z, s in ((-1.6, -1), (4.2, 1)):
        poly(roof, [(-2.2, 14.6, z), (2.2, 14.6, z), (0, 15.4, z)], k, (0, 0, s))
    put(m, roof)
    box(m, -2.3, 2.3, 11.0, 13.2, 4.2, 6.0, M["concrete"], bottom=True)
    # The driver's cab hangs out beside the jib's foot.
    box(m, 1.5, 3.1, 11.6, 14.0, -3.4, -1.4, k, bottom=True)
    window(m, (2.3, 13.0, -3.4), (0, 0, -1), 1.3, 1.2, WH, GL)
    window(m, (3.1, 13.0, -2.4), (1, 0, 0), 1.3, 1.2, WH, GL)
    for s in (-1, 1):
        for z in (0.0, 2.6):
            window(m, (s * 2.2, 13.2, z), (s, 0, 0), 1.2, 1.1, WH, GL)
    door(m, (0.0, 11.4, -1.6), (0, 0, -1), 0.9, 2.0, M["trim_brown"], ST)
    for s in (-1, 1):
        beam(m, (s * 1.6, 11.4, -1.4), (s * 0.7, 20.5, 1.2), k, 0.28)
        beam(m, (s * 1.6, 11.4, 4.4), (s * 0.7, 20.5, 1.2), k, 0.2)
    beam(m, (-0.9, 20.5, 1.2), (0.9, 20.5, 1.2), k, 0.3)
    if not jib:
        return
    foot, head = (0.0, JIB_FOOT[0], JIB_FOOT[1]), (0.0, JIB_HEAD[0], JIB_HEAD[1])
    lattice(m, foot, head, 1.9, 0.7, k, 13)
    for s in (-1, 1):
        beam(m, (s * 0.7, 20.5, 1.2), (s * 0.35, JIB_HEAD[0], JIB_HEAD[1]), ST, 0.09)
        beam(m, (s * 0.3, JIB_HEAD[0], JIB_HEAD[1] - 0.3), (s * 0.05, 14.0, JIB_HEAD[1] - 0.3), ST, 0.06)
    K.wheel(m, (0.0, JIB_HEAD[0], JIB_HEAD[1] - 0.1), 0.55, 0.3, ST, n=10)
    box(m, -0.35, 0.35, 13.0, 14.0, JIB_HEAD[1] - 0.6, JIB_HEAD[1], ST, bottom=True)
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(m, (0.0, 13.0, JIB_HEAD[1] - 0.3), (sx * 1.0, 11.0, JIB_HEAD[1] - 0.3 + sz * 0.8), TM, 0.05)
    box(m, -1.1, 1.1, 9.6, 11.0, JIB_HEAD[1] - 1.2, JIB_HEAD[1] + 0.6, TM, bottom=True)


def harbour_crane():
    """A quay's portal crane: a slewing jib crane 35 m to its jib's head on a portal that spans the front rails."""
    rng = S.seeded("harbour_crane")
    md = Model()
    n, f = md.near, md.far
    crane_portal(n)
    crane_top(n)
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(f, (sx * 4.2, 0.0, sz * GAUGE / 2), (sx * 2.6, 9.6, sz * 3.0), CP, 0.7)
    box(f, -3.4, 3.4, 9.4, 10.9, -3.8, 3.8, CP, bottom=True)
    box(f, -2.3, 2.3, 10.9, 15.2, -1.8, 6.0, CP)
    for s in (-1, 1):
        beam(f, (s * 1.6, 11.4, 0.8), (s * 0.5, 20.5, 1.2), CP, 0.4)
    beam(f, (0.0, *JIB_FOOT), (0.0, *JIB_HEAD), CP, 0.9)
    beam(f, (0.0, 20.5, 1.2), (0.0, *JIB_HEAD), ST, 0.16)
    box(f, -1.1, 1.1, 9.6, 13.5, JIB_HEAD[1] - 1.2, JIB_HEAD[1] + 0.6, TM, bottom=True)
    md.cols += [col_box(s * 3.4 - 1.0, s * 3.4 + 1.0, 0.0, 9.4, -5.3, 5.3) for s in (-1, 1)]
    md.cols += [col_box(-3.4, 3.4, 9.4, 15.4, -3.8, 6.0), col_box(-0.9, 0.9, 15.4, 20.6, 0.2, 2.4)]
    length = math.hypot(JIB_HEAD[0] - JIB_FOOT[0], JIB_HEAD[1] - JIB_FOOT[1])
    tilt = math.degrees(math.atan2(JIB_HEAD[0] - JIB_FOOT[0], -(JIB_HEAD[1] - JIB_FOOT[1])))
    md.cols.append(col_box(-0.7, 0.7, -0.7, 0.7, -length, 0.0, rot(rx=tilt), (0.0, *JIB_FOOT)))
    # The wreck: two legs folded, the house down on the quay and burnt, the jib lying along the quay.
    W, F = md.wreck, md.wreck_far
    A.scorch(W, (-7, 7, -7, 7), s=1.2)
    p = Mesh()
    crane_portal(p)
    put(W, A.lay(A.charred(p, rng, 0.3), rot(rx=-4, ry=6, rz=20), (-1.5, 0, 0.5), sink=3.3))
    t = Mesh()
    crane_top(t, jib=False)
    t = moved(t, None, (0, -10.9, 0))
    put(W, A.lay(A.charred(t, rng, 0.5, keep=(GL,)), rot(rx=12, ry=24, rz=-62), (8.0, 0, 1.6), sink=0.7))
    # The boom snapped into two lengths, both on the ground.
    for a, b, wa, wb, at, turn in ((0.0, 0.55, 1.9, 1.25, (11.0, 0, -2.5), -8), (0.55, 1.0, 1.25, 0.7, (27.0, 0, -4.4), 21)):
        j = Mesh()
        lattice(j, (0, 0, 0), (length * (b - a), 0, 0), wa, wb, CP, int(13 * (b - a)) + 1)
        put(W, A.lay(A.charred(j, rng, 0.25), rot(ry=turn, rx=14), at, sink=0.15))
    A.heap(W, CH, 3.0, 2.0, 3.0, 1.3, rng)
    md.debris += scatter(rng, (-6, 10, -6, 6), [CP, ST, CH, TM], 8, big=1.2)
    A.scorch(F, (-7, 7, -7, 7), s=1.2, n=8)
    box(F, -5.0, 3.0, 0.0, 6.0, -4.5, 4.5, CP)
    box(F, 4.5, 11.5, 0.0, 4.0, -2.0, 4.6, CH)
    beam(F, (11.0, 0.8, -2.5), (38.0, 0.6, -6.0), CP, 1.2)
    md.wreck_cols += [col_box(-5.0, 3.0, 0.0, 6.0, -4.5, 4.5), col_box(4.5, 11.5, 0.0, 4.0, -2.0, 4.6), col_box(11.0, 38.0, 0.0, 1.6, -8.0, -1.5)]
    return md


# ---- the oil tank

TANK_R, TANK_H, BUND = 11.0, 11.5, 16.5


def bund(m, far=False):
    """The low concrete wall round the tank, and the gravel inside it."""
    b = BUND
    poly(m, [(-b, 0.04, -b), (b, 0.04, -b), (b, 0.04, b), (-b, 0.04, b)], M["yard"], UP)
    A.tub(m, -b, b, 0.0, 1.3, -b, b, CO, t=0.4, floor=0.05, floor_k=M["yard"], rim_k=CO)
    if not far:
        K.stairs(m, (0.0, 0.0, b), (0, 0, 1), 1.4, 1.3, 5, CO)


def oil_tank():
    """A riveted fuel oil tank, 22 m across and 11.5 m to its eave, in a bund: five courses of plate, a shallow cone
    roof with a rail and a vent, a stair winding up the shell, and the valve and pipe at its foot."""
    rng = S.seeded("oil_tank")
    md = Model()
    n, f = md.near, md.far
    TS = M["tank_silver"]
    bund(n)
    bund(f, far=True)
    course = TANK_H / 5
    for i in range(5):
        # Each course laps outside the one over it, so a ring of shadow stands at every seam.
        r = TANK_R + 0.05 * (4 - i)
        cylinder(n, 0, 0, r, i * course, (i + 1) * course, 40, TS)
        for a in range(8):
            t = 2 * math.pi * (a + 0.5 * (i % 2)) / 8
            c, s = math.cos(t), math.sin(t)
            beam(n, ((r + 0.02) * c, i * course + 0.05, (r + 0.02) * s), ((r + 0.02) * c, (i + 1) * course - 0.05, (r + 0.02) * s), TS, 0.09)
    cylinder(n, 0, 0, TANK_R + 0.25, TANK_H - 0.12, TANK_H + 0.06, 40, ST, top=TS, cone=1.7, bottom=ST)
    cylinder(n, 0, 0, 0.4, TANK_H + 1.6, TANK_H + 2.4, 10, ST)
    cylinder(n, 0, 0, 0.65, TANK_H + 2.4, TANK_H + 2.5, 10, ST, top=ST, cone=0.3, bottom=ST)
    # The rail round the roof's edge and the stair, winding a third of the way round.
    m = 28
    ring = [V(((TANK_R + 0.1) * math.cos(2 * math.pi * i / m), TANK_H + 0.06, (TANK_R + 0.1) * math.sin(2 * math.pi * i / m))) for i in range(m)]
    for i in range(m):
        beam(n, ring[i], ring[i] + UP * 1.05, ST, 0.06)
        for y in (0.55, 1.05):
            beam(n, ring[i] + UP * y, ring[(i + 1) % m] + UP * y, ST, 0.05)
    steps = 44
    for i in range(steps):
        t0, t1 = (0.35 + 2.3 * (i + j) / steps for j in (0, 1))
        y = TANK_H * (i + 1) / steps
        inner, outer = TANK_R + 0.22, TANK_R + 1.15
        pts = [(inner * math.cos(t0), y, inner * math.sin(t0)), (outer * math.cos(t0), y, outer * math.sin(t0)),
               (outer * math.cos(t1), y, outer * math.sin(t1)), (inner * math.cos(t1), y, inner * math.sin(t1))]
        poly(n, pts, ST, UP)
        poly(n, [(a, b - 0.05, c) for a, b, c in pts], ST, -UP)
        if i % 4 == 0:
            q = V((outer * math.cos(t0), y, outer * math.sin(t0)))
            beam(n, q, q + UP * 1.0, ST, 0.06)
            beam(n, q - UP * 0.1, (inner * math.cos(t0), y - 1.0, inner * math.sin(t0)), ST, 0.07)
            if i + 4 <= steps:
                t2 = 0.35 + 2.3 * (i + 4) / steps
                e = V((outer * math.cos(t2), TANK_H * (i + 5) / steps, outer * math.sin(t2)))
                beam(n, q + UP * 1.0, e + UP * 1.0, ST, 0.06)
    # The outlet: a valve at the shell's foot and its pipe over the bund.
    A.drum_x(n, TANK_R - 0.2, BUND + 2.4, 0.9, -3.0, 0.28, M["oxide"])
    cylinder(n, TANK_R + 2.0, -3.0, 0.5, 0.35, 1.45, 10, ST, top=ST, bottom=ST)
    K.spoked(n, (TANK_R + 2.0, 1.9, -3.0), 0.45, RU, n=10, spokes=4, t=0.07)
    cylinder(f, 0, 0, TANK_R, 0.0, TANK_H, 18, TS, top=TS, cone=1.7)
    md.cols += [col_cyl(0, 0, TANK_R + 0.2, 0.0, TANK_H + 0.1, n=12, cone=1.7)]
    b = BUND
    md.cols += [col_box(-b, b, 0.0, 1.3, -b, -b + 0.4), col_box(-b, b, 0.0, 1.3, b - 0.4, b), col_box(-b, -b + 0.4, 0.0, 1.3, -b, b), col_box(b - 0.4, b, 0.0, 1.3, -b, b)]
    # The wreck: the shell torn open to its lower courses, bulged and burnt, the roof down inside it, the bund
    # full of char.
    W, F = md.wreck, md.wreck_far
    bund(W)
    A.scorch(W, (-b, b, -b, b), s=0.94, y=0.12)
    count, row = 40, 0.45
    tops = []
    for i in range(count):
        a = 2 * math.pi * i / count
        # One side stands to two thirds, the other is split down to the first course.
        tops.append(1.6 + 6.0 * (0.5 + 0.5 * math.cos(a - 0.7)) ** 1.4 + rng.uniform(-0.35, 0.35))

    def at(i, y, r=TANK_R):
        # Fire softens plate: the shell buckles in slow waves that grow with height.
        a = 2 * math.pi * i / count
        r += y * (0.13 * math.sin(3 * a + 1.0) + 0.05 * math.sin(8 * a)) - 0.012 * y * y
        return V((r * math.cos(a), y, r * math.sin(a)))
    for i in range(count):
        j = (i + 1) % count
        a = 2 * math.pi * (i + 0.5) / count
        out = V((math.cos(a), 0.0, math.sin(a)))
        steps = max(int(math.ceil(max(tops[i], tops[j]) / row)), 1)
        for b in range(steps):
            y = [min(b * row, tops[i]), min(b * row, tops[j]), min((b + 1) * row, tops[j]), min((b + 1) * row, tops[i])]
            # Paint is left low on the far side of the fire, burnt to rust over it, sooted toward the torn edge.
            heat = b * row / 4.0 + 0.45 * math.sin(2 * a + 2.2) + 0.15 * math.sin(5 * a) + rng.uniform(-0.05, 0.05)
            k = TS if heat < 0.15 else RU if heat < 0.85 else CH
            for r, face, o in ((TANK_R, k, out), (TANK_R - 0.12, CH, -out)):
                p = [at(i, y[0], r), at(j, y[1], r), at(j, y[2], r), at(i, y[3], r)]
                for tri in ((p[0], p[1], p[2]), (p[0], p[2], p[3])):
                    if np.linalg.norm(np.cross(tri[1] - tri[0], tri[2] - tri[0])) > 1e-4:
                        poly(W, list(tri), face, o)
    # The roof fell in; two plates of the split side lie peeled out over the bund.
    for i in range(7):
        slab(W, (RU, CH, TS)[i % 3], rng.uniform(5, 8), rng.uniform(4, 6), rot(rng.uniform(-24, 24), rng.uniform(0, 180), rng.uniform(-24, 24)),
             (rng.uniform(-5, 5), rng.uniform(0.9, 2.4), rng.uniform(-5, 5)), t=0.06)
    for x, z, ry in ((-13.0, -7.0, 28), (-9.0, -12.6, 70)):
        slab(W, RU, 4.2, 5.6, rot(rng.uniform(-5, 5), ry, 9), (x, 0.75, z), t=0.06)
    for x, z in ((-3.0, 2.0), (4.0, -3.0), (13.6, 6.0), (-13.4, -8.0)):
        A.heap(W, CH, x, z, 2.4, 1.0, rng)
    A.drum_x(W, TANK_R + 0.4, BUND + 2.4, 0.9, -3.0, 0.28, CH)
    md.debris += scatter(rng, (-11, 11, -11, 11), [TS, CH, ST], 10, big=1.6)
    bund(F, far=True)
    A.scorch(F, (-b, b, -b, b), s=0.94, y=0.12, n=8)
    cylinder(F, 0, 0, TANK_R, 0.0, 4.0, 12, CH, inner=CH, tops=[tops[i * count // 12] for i in range(12)])
    md.wreck_cols += [col_cyl(0, 0, TANK_R, 0.0, 3.0, n=10)] + [K.moved(c) for c in md.cols[1:]]
    return md


# ---- the tramp steamer

# Her half length at the deck, half beam, keel, and main deck at the middle. The three islands' reach along her and
# their height over the main deck.
HALF, BEAM, KEEL, MAIN = 50.0, 7.0, -6.0, 3.0
ISLANDS = ((-50.0, -37.0), (-10.0, 14.0), (36.0, 50.0))
ISLE = 2.4
STATIONS = (-50.0, -49.5, -48.4, -46.5, -44.0, -41.0, -37.0, -32.0, -26.0, -18.0, -10.0, 2.0, 14.0, 20.0, 26.0, 31.0, 36.0, 40.0, 43.5, 46.5, 48.6, 50.0)
FAR_STATIONS = (-50.0, -48.4, -44.0, -37.0, -26.0, -10.0, 14.0, 26.0, 36.0, 43.5, 50.0)
HATCHES = ((28.0, 34.0), (16.0, 22.5), (-20.5, -12.5), (-35.0, -27.5))
MASTS = (25.2, -24.0)


def sheer(x):
    """The main deck's height at x: she rises toward both ends."""
    return MAIN + (1.7 if x > 0 else 0.9) * (x / HALF) ** 2


def isle(x0, x1):
    """Whether the stretch from x0 to x1 lies on one of the raised islands."""
    return any(a - 0.01 <= x0 and x1 <= b + 0.01 for a, b in ISLANDS)


def frame(x, level):
    """The point (x, half breadth) of her side at station x on a level: 0 the keel, 1 the bilge, 2 the boot
    topping, 3 the deck's edge. Each level has its own ends, so the stem rakes and the counter overhangs."""
    full = (5.6, 6.9, BEAM, BEAM)[level]
    if x > 20.0:
        t = (x - 20.0) / (HALF - 20.0)
        end, p = ((45.5, 1.25), (46.6, 1.45), (48.4, 1.9), (50.0, 2.5))[level]
        return 20.0 + (end - 20.0) * t, max(full * (1.0 - t ** p), 0.10)
    if x < -26.0:
        t = (-26.0 - x) / (HALF - 26.0)
        if level == 3:
            return x, max(full * math.sqrt(max(1.0 - t ** 3.4, 0.0)), 0.9)
        end, p = ((-44.0, 1.2), (-44.6, 1.4), (-46.0, 1.8))[level]
        return -26.0 + (end + 26.0) * t, max(full * (1.0 - t ** p), 0.10)
    return x, full


def hull(m, stations, near=True):
    """Her plating in two strakes of colour, the decks, the breaks of the islands, and in the wells a bulwark."""
    ys = (KEEL, -4.9, 0.55)

    def at(x, level, s, y=None):
        fx, h = frame(x, level)
        return V((fx, ys[level] if y is None else y, s * h))

    def inside(x, s, y, rail, gap=0.05):
        # The point at height y on her side below a rail at height rail, gap within the plating: where a deck meets it.
        a, b = at(x, 2, s), at(x, 3, s, rail)
        p = a + (b - a) * (y - a[1]) / (b[1] - a[1])
        return V((p[0], y, s * max(abs(p[2]) - gap, 0.05)))
    for x0, x1 in zip(stations, stations[1:]):
        up = isle(x0, x1)
        d0, d1 = sheer(x0), sheer(x1)
        r0, r1 = (d0 + ISLE, d1 + ISLE) if up else (d0 + 1.05, d1 + 1.05)
        for s in (-1, 1):
            rows = [(at(x0, 0, s), at(x1, 0, s)), (at(x0, 1, s), at(x1, 1, s)), (at(x0, 2, s), at(x1, 2, s)),
                    (at(x0, 3, s, r0), at(x1, 3, s, r1))]
            for j, k in enumerate((M["boot_red"], M["boot_red"], HB)):
                (a, b), (c, d) = rows[j], rows[j + 1]
                out = (a + b + c + d) / 4 - V((min(max((x0 + x1) / 2, -30.0), 24.0), 1.0, 0.0))
                for tri in ((a, b, d), (a, d, c)):
                    if np.linalg.norm(np.cross(tri[1] - tri[0], tri[2] - tri[0])) > 1e-6:
                        poly(m, list(tri), k, out)
            if not up:
                # The bulwark's inner side, facing the deck.
                a, b, c, d = at(x0, 3, s, r0), at(x1, 3, s, r1), inside(x1, s, r1, r1, 0.15), inside(x0, s, r0, r0, 0.15)
                poly(m, [inside(x0, s, d0, r0, 0.15), inside(x1, s, d1, r1, 0.15), c, d], WH, (0, 0, -s))
                poly(m, [a, b, c, d], WH, UP)
        y0, y1 = (d0 + ISLE, d1 + ISLE) if up else (d0, d1)
        poly(m, [inside(x0, -1, y0, r0), inside(x1, -1, y1, r1), inside(x1, 1, y1, r1), inside(x0, 1, y0, r0)], M["deck"], UP)
    # The counter's transom, and the islands' end bulkheads over the wells.
    a, b = at(-HALF, 2, 1), at(-HALF, 3, 1, sheer(-HALF) + ISLE)
    poly(m, [a, b, b * V((1, 1, -1)), a * V((1, 1, -1))], HB, (-1, -0.4, 0))
    for x, s in ((-37.0, 1), (-10.0, -1), (14.0, 1), (36.0, -1)):
        h, y = frame(x, 3)[1], sheer(x)
        poly(m, [(x, y, -h), (x, y, h), (x, y + ISLE, h), (x, y + ISLE, -h)], WH, (s, 0, 0))
        if near:
            for z in (-3.6, 3.6):
                door(m, (x, y + 0.15, z), (s, 0, 0), 0.9, 1.9, M["trim_brown"], WH)


def portholes(m, x0, x1, y, z, s, count, r=0.22):
    """A row of round lights in brass rims on a side facing s."""
    for x in np.linspace(x0, x1, count):
        ring = [(x + r * math.cos(2 * math.pi * i / 8), y + r * math.sin(2 * math.pi * i / 8), z + s * 0.03) for i in range(8)]
        poly(m, ring, GL, (0, 0, s))


def cowl(m, x, y, z, h, r=0.38):
    """A ventilator: a pipe and its cowl turned forward."""
    cylinder(m, x, z, r * 0.7, y, y + h, 8, M["ship_buff"])
    c = Mesh()
    cylinder(c, 0, 0, r * 0.75, -0.45, 0.0, 8, M["ship_buff"], bottom=M["ship_buff"])
    A.frustum(c, 0, 0, r * 0.75, r * 1.5, 0.0, 0.5, 8, M["ship_buff"], top=M["boot_red"])
    put(m, c, rot(rz=-80), (x, y + h, z))


def lifeboat(m, x, y, z, s):
    """A lifeboat under its canvas in a pair of davits, outboard toward s."""
    plan = [(-3.6, 0.0), (-2.4, 0.85), (0.0, 1.1), (2.4, 0.85), (3.6, 0.0)]
    for side in (-1, 1):
        for (xa, ha), (xb, hb) in zip(plan, plan[1:]):
            low = [V((x + xa * 0.86, y, z + side * ha * 0.35)), V((x + xb * 0.86, y, z + side * hb * 0.35))]
            top = [V((x + xa, y + 1.0, z + side * ha)), V((x + xb, y + 1.0, z + side * hb))]
            for tri in ((low[0], low[1], top[1]), (low[0], top[1], top[0])):
                if np.linalg.norm(np.cross(tri[1] - tri[0], tri[2] - tri[0])) > 1e-6:
                    poly(m, list(tri), WH, (0, -0.3, side))
            crown = [V((x + xa, y + 1.0 + (0.45 if ha else 0), z)), V((x + xb, y + 1.0 + (0.45 if hb else 0), z))]
            for tri in ((top[0], top[1], crown[1]), (top[0], crown[1], crown[0])):
                if np.linalg.norm(np.cross(tri[1] - tri[0], tri[2] - tri[0])) > 1e-6:
                    poly(m, list(tri), M["tarp"], (0, 1, side * 0.4))
    for dx in (-2.8, 2.8):
        pts = [(x + dx, y - 1.0, z - s * 1.5), (x + dx, y + 1.9, z - s * 1.5), (x + dx, y + 2.7, z - s * 0.9), (x + dx, y + 2.7, z)]
        for p, q in zip(pts, pts[1:]):
            beam(m, p, q, WH, 0.16)
        beam(m, (x + dx, y + 2.7, z), (x + dx * 0.9, y + 1.2, z), ST, 0.05)


def winch(m, x, y, z):
    """A steam deck winch: a bed, two side frames and a drum across."""
    box(m, x - 0.9, x + 0.9, y, y + 0.2, z - 0.8, z + 0.8, ST)
    for s in (-1, 1):
        box(m, x - 0.6, x + 0.6, y + 0.2, y + 1.0, z + s * 0.55 - 0.06, z + s * 0.55 + 0.06, RU)
    d = Mesh()
    cylinder(d, 0, 0, 0.32, -0.75, 0.75, 8, ST, top=ST, bottom=ST)
    put(m, d, rot(rx=90), (x, y + 0.75, z))


def mast(m, x, broken=False, far=False):
    """A cargo mast on its winch house, its four derricks stowed low over the hatches fore and aft, with the topping
    lifts, the shrouds and the crosstrees."""
    y = sheer(x)
    k = M["ship_buff"]
    top = 27.0 if not broken else 11.5
    if not far:
        box(m, x - 1.9, x + 1.9, y, y + 2.3, -3.2, 3.2, WH)
        door(m, (x - 1.9, y + 0.1, 1.2), (-1, 0, 0), 0.8, 1.8, M["trim_brown"], WH)
    A.frustum(m, x, 0.0, 0.42, 0.2, y, top, 8 if not far else 4, k, top=k)
    if broken:
        return
    box(m, x - 0.35, x + 0.35, 20.3, 20.6, -2.4, 2.4, k, bottom=True)
    for fore in (-1, 1):
        for s in (-1, 1):
            foot, head = V((x + fore * 1.4, y + 2.7, s * 2.2)), V((x + fore * 9.6, y + 9.4, s * 2.7))
            beam(m, foot, head, k, 0.24 if not far else 0.4)
            if not far:
                beam(m, head, (x, 20.4, s * 2.2), ST, 0.05)
    if far:
        return
    for s in (-1, 1):
        for dx in (-3.4, -1.7, 1.7, 3.4):
            beam(m, (x + dx, sheer(x + dx) + 1.0, s * (BEAM - 0.15)), (x, 20.3, s * 0.3), ST, 0.05)
    for z in (-1.9, 1.9):
        for dx in (-3.3, 3.3):
            winch(m, x + dx, sheer(x + dx), z)


def funnel(m, x, y, h, n=16):
    """The funnel, buff with a blue band and a black top."""
    for y0, y1, k in ((0.0, 0.52, M["ship_buff"]), (0.52, 0.72, M["funnel_blue"]), (0.72, 0.8, M["ship_buff"]), (0.8, 1.0, HB)):
        cylinder(m, x, 0.0, 1.55, y + h * y0, y + h * y1, n, k)
    cylinder(m, x, 0.0, 1.66, y + h - 0.18, y + h, n, HB)
    cylinder(m, x, 0.0, 1.55, y + h - 0.6, y + h - 0.55, n, HB, top=CH)
    ring = [(x + 1.66 * math.cos(2 * math.pi * i / n), 1.66 * math.sin(2 * math.pi * i / n)) for i in range(n)]
    for i in range(n):
        (ax, az), (bx, bz) = ring[i], ring[(i + 1) % n]
        poly(m, [(ax, y + h, az), (bx, y + h, bz), (bx, y + h - 0.6, bz), (ax, y + h - 0.6, az)], CH, (x - (ax + bx) / 2, 0, -(az + bz) / 2))
    cylinder(m, x + 1.75, 0.0, 0.12, y, y + h + 0.5, 6, M["ship_buff"], top=ST)


def upperworks(m, wrecked=False):
    """The bridge house, the engine casing and what stands on the decks."""
    y = sheer(2.0) + ISLE
    # The accommodation, then the captain's deck and the wheelhouse at its fore end, bridge wings to her sides.
    box(m, -8.0, 11.0, y, y + 2.5, -5.2, 5.2, WH, top=False)
    box(m, -8.6, 11.8, y + 2.5, y + 2.66, -6.9, 6.9, M["deck"], bottom=True)
    b = y + 2.66
    for s in (-1, 1):
        portholes(m, -7.0, 10.0, y + 1.6, s * 5.2, s, 9, r=0.24)
        for x in (-3.4, 5.4):
            door(m, (x, y + 0.1, s * 5.2), (0, 0, s), 0.85, 1.95, M["varnish"], WH)
        portholes(m, -8.0, 12.0, sheer(2) + 1.35, s * BEAM, s, 10)
        portholes(m, 38.5, 43.0, sheer(40) + 1.3, s * (frame(41.0, 3)[1] - 0.25), s, 1)
        for x in np.arange(-8.0, 12.0, 3.8):
            beam(m, (x, y, s * 6.8), (x, y + 2.5, s * 6.8), WH, 0.12)
        open_rail(m, (-9.7, y, s * 6.8), (13.7, y, s * 6.8), WH)
        open_rail(m, (-8.5, b, s * 6.8), (4.4, b, s * 6.8), WH)
    box(m, 3.0, 10.4, b, b + 2.4, -4.2, 4.2, WH, top=False)
    box(m, 2.6, 11.2, b + 2.4, b + 2.55, -7.2, 7.2, M["deck"], bottom=True)
    w = b + 2.55
    for z in np.arange(-3.0, 3.1, 1.5):
        window(m, (10.4, b + 1.5, z), (1, 0, 0), 0.8, 0.8, M["varnish"], GL, panes=(1, 1))
    box(m, 5.2, 10.0, w, w + 2.3, -3.0, 3.0, M["varnish"], top=False)
    box(m, 4.8, 10.6, w + 2.3, w + 2.45, -3.5, 3.5, WH, bottom=True)
    for z in np.arange(-2.4, 2.5, 0.96):
        window(m, (10.0, w + 1.5, z), (1, 0, 0), 0.72, 0.9, WH, GL, panes=(1, 1))
    for s in (-1, 1):
        for x in (6.2, 7.6, 9.0):
            window(m, (x, w + 1.5, s * 3.0), (0, 0, s), 0.9, 0.9, WH, GL, panes=(1, 1))
        # The wing's dodger, canvas laced to its rail.
        box(m, 9.9, 10.0, w, w + 1.1, *sorted((s * 3.0, s * 7.1)), M["ship_white"], bottom=True)
        box(m, 6.0, 10.0, w, w + 1.1, *sorted((s * 7.05, s * 7.15)), M["ship_white"], bottom=True)
    # The engine casing with its skylight, behind the bridge.
    box(m, -7.4, 1.6, b, b + 2.2, -2.6, 2.6, WH)
    sk = Mesh()
    K.gable_roof(sk, 1.3, 0.35, 1.0, -1.7, 1.7, GL, 0.05)
    put(m, sk, rot(ry=90), (-5.3, b + 2.2, 0))
    for x, z in ((0.6, 1.9), (0.6, -1.9), (-3.6, 1.9), (-3.6, -1.9)):
        cowl(m, x, b + 2.2, z, 1.9)
    if not wrecked:
        funnel(m, -1.6, b + 2.2, 8.6)
        for s in (-1, 1):
            lifeboat(m, -4.2, b + 0.9, s * 5.7, s)
    # Hatches: a steel coaming, boards and a tarpaulin battened over them.
    for x0, x1 in HATCHES:
        yh = min(sheer(x0), sheer(x1))
        box(m, x0, x1, yh, yh + 1.15, -3.0, 3.0, RU, top=False)
        prof = [(-3.1, yh + 1.1), (3.1, yh + 1.1), (3.1, yh + 1.25), (0.0, yh + 1.5), (-3.1, yh + 1.25)]
        t = Mesh()
        K.prism(t, prof, x0 - 0.08, x1 + 0.08, M["tarp"], M["tarp"])
        put(m, t, rot(ry=90))
    for x in MASTS:
        if not (wrecked and x > 0):
            mast(m, x)
        else:
            mast(m, x, broken=True)
    # The poop: the steering house, the docking rail and the ensign's staff. The forecastle: the windlass,
    # its ventilators, bollards, and the anchors at their hawse pipes.
    p = sheer(-44.0) + ISLE
    box(m, -46.0, -40.5, p, p + 2.2, -2.8, 2.8, WH, top=False)
    box(m, -46.4, -40.1, p + 2.2, p + 2.34, -3.2, 3.2, M["deck"], bottom=True)
    for s in (-1, 1):
        portholes(m, -45.0, -41.5, p + 1.4, s * 2.8, s, 3)
        pts = [(x, sheer(x) + ISLE, s * (frame(x, 3)[1] - 0.15)) for x in (-37.3, -41.0, -44.0, -46.5, -48.4, -49.5)]
        for a, c in zip(pts, pts[1:]):
            open_rail(m, a, c, WH)
        pts = [(x, sheer(x) + ISLE, s * max(frame(x, 3)[1] - 0.15, 0.1)) for x in (36.3, 40.0, 43.5, 46.5, 48.6, 49.6)]
        for a, c in zip(pts, pts[1:]):
            open_rail(m, a, c, WH)
        x, h = 45.4, frame(45.4, 3)[1]
        box(m, x - 0.5, x + 0.5, 3.3, 3.6, *sorted((s * (h - 0.9), s * (h - 0.1))), ST, bottom=True)
        beam(m, (x, 3.4, s * (h - 0.35)), (x, 5.6, s * (h + 0.05)), ST, 0.24)
        bollard(m, 41.5, sheer(41.5) + ISLE, s * 3.4)
        bollard(m, -39.0, sheer(-39) + ISLE, s * 5.4)
    beam(m, (-49.2, p, 0), (-50.6, p + 4.4, 0), WH, 0.1)
    f = sheer(43.0) + ISLE
    box(m, 42.4, 44.0, f, f + 0.3, -1.6, 1.6, ST)
    d = Mesh()
    cylinder(d, 0, 0, 0.42, -1.5, 1.5, 10, RU, top=ST, bottom=ST)
    put(m, d, rot(rx=90), (43.2, f + 0.85, 0))
    for z in (-1.5, 1.5):
        cowl(m, 38.2, sheer(38) + ISLE, z, 1.7)
    # Standing rigging: the stays to the bow and between the masts.
    if not wrecked:
        beam(m, (MASTS[0], 25.0, 0), (49.4, sheer(49) + ISLE + 0.4, 0), ST, 0.05)
        beam(m, (MASTS[0], 26.4, 0), (MASTS[1], 26.4, 0), ST, 0.04)
        beam(m, (MASTS[1], 25.0, 0), (-47.0, p + 2.3, 0), ST, 0.05)


def blister(m, c, rx, ry, k, s, rng, n=18):
    """An irregular patch of k on her side about c, rx by ry, facing s."""
    ring = [c + V((rx * rng.uniform(0.75, 1.1) * math.cos(2 * math.pi * i / n), ry * rng.uniform(0.75, 1.1) * math.sin(2 * math.pi * i / n), 0.0)) for i in range(n)]
    for i in range(n):
        poly(m, [c, ring[i], ring[(i + 1) % n]], k, (0, 0, s))


def ship_cols(sink=0.0, R=None):
    """Her hulls: the middle body, the bow and the stern as closed wedges, the bridge house and the masts."""
    top = MAIN + ISLE
    out = [col_box(-32.0, 26.0, KEEL, MAIN + 1.0, -BEAM, BEAM),
           S.col_plan([(26.0, -6.7), (40.0, -4.6), (50.0, -0.3), (50.0, 0.3), (40.0, 4.6), (26.0, 6.7)], KEEL + 1.5, top + 1.4),
           S.col_plan([(-50.0, -2.4), (-44.0, -5.8), (-32.0, -7.0), (-32.0, 7.0), (-44.0, 5.8), (-50.0, 2.4)][::-1], -1.0, top + 0.8),
           col_box(-10.0, 14.0, MAIN, top + 0.2, -BEAM, BEAM), col_box(-8.0, 11.0, top, top + 5.2, -5.2, 5.2)]
    return [moved(c, R, (0, -sink, 0)) for c in out]


def freighter():
    """A three-island tramp steamer, 100 m by 14 m: a black hull with red boot topping, a white bridge house, a buff
    funnel with a blue band, four hatches and two masts with their derricks."""
    rng = S.seeded("freighter")
    md = Model()
    n, f = md.near, md.far
    hull(n, STATIONS)
    upperworks(n)
    hull(f, FAR_STATIONS, near=False)
    y = sheer(2.0) + ISLE
    box(f, -8.0, 11.0, y, y + 2.6, -5.6, 5.6, WH)
    box(f, 3.0, 10.4, y + 2.6, y + 5.2, -4.6, 4.6, WH)
    box(f, 5.2, 10.0, y + 5.2, y + 7.6, -3.2, 3.2, M["varnish"])
    box(f, -7.4, 1.6, y + 2.6, y + 4.8, -2.6, 2.6, WH)
    for y0, y1, k in ((0.0, 0.52, M["ship_buff"]), (0.52, 0.72, M["funnel_blue"]), (0.72, 1.0, HB)):
        cylinder(f, -1.6, 0.0, 1.55, y + 4.8 + 8.6 * y0, y + 4.8 + 8.6 * y1, 8, k, top=HB if y1 == 1.0 else None)
    for x0, x1 in HATCHES:
        yh = min(sheer(x0), sheer(x1))
        box(f, x0, x1, yh, yh + 1.3, -3.0, 3.0, M["tarp"])
    for x in MASTS:
        mast(f, x, far=True)
    p = sheer(-44.0) + ISLE
    box(f, -46.0, -40.5, p, p + 2.3, -2.8, 2.8, WH)
    md.cols += ship_cols() + [col_cyl(-1.6, 0.0, 1.6, y + 4.8, y + 13.4, n=6)] + [col_cyl(x, 0.0, 0.5, sheer(x), 27.0, n=6) for x in MASTS]
    # The wreck: settled 2 m onto the bed by the head, lying over to one side with her well decks awash, burnt out
    # amidships, the funnel across the boat deck, the foremast gone over the side and a torn hole at her fore hold.
    W, F = md.wreck, md.wreck_far
    R = rot(rx=13.0) @ rot(rz=-1.2)
    body = Mesh()
    hull(body, STATIONS)
    # Her paint burnt off in patches round the bridge, rust with soot over it.
    for x, s, rx, ry, k in ((3.0, -1, 11.0, 1.5, RU), (-4.0, -1, 4.5, 1.1, CH), (7.0, -1, 3.5, 0.9, CH), (1.0, 1, 9.0, 1.4, RU), (-3.0, 1, 5.0, 1.0, CH)):
        blister(body, V((x, 3.7, s * (BEAM + (0.03 if k == RU else 0.05)))), rx, ry, k, s, rng)
    top = Mesh()
    upperworks(top, wrecked=True)
    top = A.charred(top, rng, 0.5, keep=(GL,))
    put(body, top)
    stack = Mesh()
    funnel(stack, 0.0, 0.0, 8.0)
    put(body, A.charred(stack, rng, 0.35), rot(rx=78, ry=-24), (-3.0, y + 4.6, 1.0))
    pole = Mesh()
    A.frustum(pole, 0.0, 0.0, 0.34, 0.2, 0.0, 16.0, 8, M["ship_buff"], top=M["ship_buff"])
    put(body, pole, rot(rx=104, ry=18), (MASTS[0], 11.2, 0.4))
    # The hole: a ragged star of dark on the raised side with its plates curled out round it.
    side = -1
    centre, star = V((20.5, 1.4, side * (BEAM + 0.04))), []
    for i in range(14):
        a = 2 * math.pi * i / 14
        r = rng.uniform(2.5, 3.0) if i % 2 else rng.uniform(1.9, 2.3)
        star.append(centre + V((r * 1.35 * math.cos(a), r * 0.72 * math.sin(a), 0.0)))
    blister(body, centre - V((0, 0, side * 0.02)), 5.4, 2.4, RU, side, rng)
    for i in range(14):
        poly(body, [centre, star[i], star[(i + 1) % 14]], CH, (0, 0, side))
        if i % 2:
            tip = star[i] + V((0.0, 0.0, side * rng.uniform(0.5, 1.1))) + (star[i] - centre) * 0.12
            e, g = star[i - 1], star[(i + 1) % 14]
            for o in (1, -1):
                poly(body, [e, tip, g], RU, V((0, 0, side)) * o + (star[i] - centre) * -0.1 * o)
    put(W, body, R, (0.0, -2.0, 0.0))
    md.debris += scatter(rng, (-22, 22, -8, 8), [M["deck"], TM, WH, CH], 10, big=1.3)
    far = Mesh()
    hull(far, FAR_STATIONS, near=False)
    box(far, -8.0, 11.0, y, y + 4.6, -5.4, 5.4, CH)
    mast(far, MASTS[1], far=True)
    put(F, A.recoloured(far, lambda k: k if rng.uniform() > 0.2 else CH), R, (0.0, -2.0, 0.0))
    md.wreck_cols += ship_cols(2.0, R)
    return md


S.LANDMARKS = [("quay_bay", quay_bay, "Quay bay, 32 m", "harbour"), ("pier_bay", pier_bay, "Pier bay, 32 m", "harbour"),
               ("pier_head", pier_head, "Pier head, 16 m", "harbour"), ("yard_street", yard_street, "Yard street, 32 m", "harbour"),
               ("yard_track", yard_track, "Yard siding, 32 m", "harbour"), ("buffer_stop", buffer_stop, "Buffer stop", "harbour")]
S.KIT_ATLAS = {"harbour": 2048}
S.LIT = ("transit_shed", "harbour_crane", "freighter")
S.WORKS = [
    ("transit_shed", transit_shed, "Transit shed, 64 by 24 m", 2048, 512),
    ("harbour_crane", harbour_crane, "Portal crane", 1024, 512),
    ("oil_tank", oil_tank, "Fuel oil tank and bund", 1024, 512),
    ("freighter", freighter, "Tramp steamer, 100 m", 2048, 1024),
]

if __name__ == "__main__":
    S.main()
