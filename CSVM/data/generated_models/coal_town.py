"""The coal-town models, 1930s: the mine (the tipple with its gallery and
slate conveyor, the headframe with its hoist house, the powerhouse with its stack: three files placed
about one point, MINE), company houses in three paints, the company store, the church, the depot, the
water tower, and static rolling stock (coal hoppers loaded and empty, a boxcar, a caboose and a 2-8-0
locomotive with its tender). Each has a wreck and a far stand-in and stands as a destructible through
GeneratedModels. The powerhouse file adds an empty node, smoke0, at the stack's mouth.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species coal_town.
The set pieces (viaduct, tunnel, dam and their works) are setpieces.py's, on this module's blocks.
Writes models/<model>.glb.bin and, per model, its baked texture set: <model>.jpg.bin (colour),
<model>_n.jpg.bin (the Enhanced normal map, half size) and <model>_wreck.jpg.bin; with
--render the contact-sheet cells.

The geometry stands on model_kit (the node contract is farm_town.py's: near0, far, collision*,
wreck_near0, wreck_far, debris*, wreck_collision*, metres, Y up, the front facing +Z). The faces
carry CC0 photo materials from Poly Haven (MATERIALS.md), read from --photos, a folder outside the
repo; model_bake.py bakes them with ambient occlusion, ground grime and their relief into the
model's own atlas, so only the baked textures ship. A company-house variant file (company_house_2,
_3) holds only near0, far and collision*: its wreck is company_house's, as GeneratedModels reads it.

Rolling stock stands with its wheels on y = 0, the rail top, its length along X; a car on a track
stands that much over the ground. Standard gauge: wheel treads 1.5 m apart over 1.435 m rails.
"""

import argparse
import math
import os
import sys
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "model_kit"))
sys.path.insert(0, HERE)
import model_kit as K  # noqa: E402
from model_kit import (V, Model, Mesh, beam, bent, box, col_box, col_cyl, col_frustum, col_prism, cylinder,  # noqa: E402
                       door, gable_roof, low_walls, moved, obox, plank, poly, prism, put, railing,
                       rot, scatter, slab, spoked, stairs, wall_run, wheel, window)

cb = K.cb
bpy = cb.bpy
vb = cb.vb
UP = np.array((0.0, 1.0, 0.0))

# (stem, Poly Haven asset or None, tile metres, tint, paint (sRGB) or None, paint cover)
# The tile is the asset's real-world size, so a board or a brick has its true width.
MATS = [
    ("timber", "weathered_planks", 2.0, (0.92, 0.90, 0.86), None, 0.0),
    ("siding", "weathered_plank_siding", 1.57, (1.0, 1.0, 1.0), None, 0.0),
    ("clap_white", "weathered_plank_siding", 1.57, (1.0, 1.0, 1.0), (0.78, 0.77, 0.72), 0.85),
    ("clap_ochre", "weathered_plank_siding", 1.57, (1.0, 1.0, 1.0), (0.68, 0.56, 0.34), 0.85),
    ("batten_grey", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.50, 0.48, 0.44), 0.55),
    ("batten_buff", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.72, 0.62, 0.44), 0.85),
    ("trim_white", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.84, 0.83, 0.79), 0.95),
    ("trim_brown", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.34, 0.23, 0.15), 0.9),
    ("door_green", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.20, 0.28, 0.22), 0.9),
    ("oxide", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.40, 0.16, 0.11), 0.92),
    ("staves", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.33, 0.25, 0.18), 0.75),
    ("tin", "rusty_corrugated_iron", 2.0, (1.0, 1.0, 1.0), None, 0.0),
    ("tin_red", "rusty_corrugated_iron", 2.0, (1.0, 1.0, 1.0), (0.42, 0.16, 0.11), 0.6),
    ("brick", "red_brick", 1.4, (1.0, 1.0, 1.0), None, 0.0),
    ("stone", "stacked_stone_wall", 2.0, (1.0, 1.0, 1.0), None, 0.0),
    ("concrete", "dirty_concrete", 3.0, (0.95, 0.95, 0.95), None, 0.0),
    ("coal", "gravel_stones", 2.0, (0.6, 0.6, 0.62), None, 0.0),
    ("tarpaper", "tarred_gravel", 2.2, (0.55, 0.55, 0.55), None, 0.0),
    ("shingle", "grey_roof_01", 4.0, (1.0, 1.0, 1.0), None, 0.0),
    ("slate", "roof_slates_03", 3.0, (1.0, 1.0, 1.0), None, 0.0),
    ("steel", "rusty_metal_sheet", 2.0, (0.32, 0.30, 0.28), None, 0.0),
    ("black", "rusty_metal_sheet", 2.0, (0.10, 0.10, 0.10), None, 0.0),
    ("rust", "rusty_metal_02", 1.0, (0.85, 0.85, 0.85), None, 0.0),
    ("char", "weathered_planks", 2.0, (0.09, 0.08, 0.07), None, 0.0),
    ("glass", None, 1.0, (0.035, 0.042, 0.05), None, 0.0),
    # Coal dust on iron round the tipple's bins and chutes.
    ("tin_dust", "rusty_corrugated_iron", 2.0, (1.0, 1.0, 1.0), (0.12, 0.11, 0.10), 0.72),
    # The rolling stock's paints: hoppers dark grey-brown over rust, boxcar red, the engine graphite with a
    # grey smokebox. Weathered paint, never black: a dark car under the game's sun still shows its shapes.
    ("hopper_paint", "rusty_metal_02", 1.0, (0.55, 0.5, 0.45), (0.22, 0.19, 0.16), 0.88),
    ("boxcar_red", "distressed_painted_planks", 1.6, (1.0, 1.0, 1.0), (0.46, 0.19, 0.12), 0.88),
    ("loco_black", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.15, 0.15, 0.16), 0.9),
    ("smokebox", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.33, 0.33, 0.32), 0.85),
    ("truck_iron", "rusty_metal_sheet", 2.0, (1.0, 1.0, 1.0), (0.17, 0.15, 0.13), 0.75),
    # Stencilled lettering over a paint, one patch spanning 0..1 (no tile): (paint stem, lines).
    ("letters_hopper", ("hopper_paint", ("B.H.& L.", "41270")), None, (1.0, 1.0, 1.0), None, 0.0),
    ("letters_boxcar", ("boxcar_red", ("B.H.& L.", "18332")), None, (1.0, 1.0, 1.0), None, 0.0),
    ("letters_tender", ("loco_black", ("B.H.& L.",)), None, (1.0, 1.0, 1.0), None, 0.0),
    ("letters_cab", ("loco_black", ("214",)), None, (1.0, 1.0, 1.0), None, 0.0),
]
M = {name: i for i, (name, *_) in enumerate(MATS)}
CH = M["char"]
K.configure([t for _, _, t, *_ in MATS], CH)
TM, ST, GL, BK = M["timber"], M["steel"], M["glass"], M["black"]
HP, BR_CAR, LB, SB, TI = M["hopper_paint"], M["boxcar_red"], M["loco_black"], M["smokebox"], M["truck_iron"]


def seeded(name):
    return np.random.default_rng(zlib.crc32(name.encode()))


def recoloured(src, swap):
    """A copy of src with each face's material passed through swap(k)."""
    m = Mesh()
    m.faces = [(list(p), list(u), swap(k)) for p, u, k in src.faces]
    return m


def charred(src, rng, share=0.55, keep=()):
    """src burnt: each face not of a kept material turns to char at share odds."""
    return recoloured(src, lambda k: k if k in keep or rng.uniform() > share else CH)


def heap(m, k, cx, cz, r, h, rng, n=7, y=0.04):
    """A low heap of k (coal, rubble) round (cx, cz)."""
    ring = [(cx + r * rng.uniform(0.7, 1.2) * math.cos(a), cz + r * rng.uniform(0.7, 1.2) * math.sin(a))
            for a in np.linspace(0, 2 * math.pi, n + 1)[:-1]]
    apex = (cx + rng.uniform(-0.25, 0.25) * r, h, cz + rng.uniform(-0.25, 0.25) * r)
    for i in range(n):
        (ax, az), (bx, bz) = ring[i], ring[(i + 1) % n]
        poly(m, [(ax, y, az), (bx, y, bz), apex], k, ((ax + bx) / 2 - cx, 0.5, (az + bz) / 2 - cz))


def oriented_box(m, p, q, w, h, k, top=True):
    """A box of w by h cross-section from p to q (its floor's centre line), level across."""
    p, q = V(p), V(q)
    d = (q - p) / np.linalg.norm(q - p)
    x = np.cross(UP, d)
    x = x / np.linalg.norm(x)
    y = np.cross(d, x)
    b = Mesh()
    box(b, -w / 2, w / 2, 0, h, 0, float(np.linalg.norm(q - p)), k, top=top, bottom=True)
    return put(m, b, np.column_stack((x, y, d)), p)


def col_oriented(p, q, w, h):
    m = Mesh()
    oriented_box(m, p, q, w, h, 0)
    return m


def scorch(m, rect, s=1.2, y=0.05, n=18):
    """The burnt ground round a footprint grown s times: an irregular patch whose edge wanders over
    a few slow waves, a fan from its middle so it never folds. model_kit's plate is a rectangle."""
    x0, x1, z0, z1 = rect
    cx, cz, hx, hz = (x0 + x1) / 2, (z0 + z1) / 2, (x1 - x0) / 2 * s, (z1 - z0) / 2 * s
    rng = np.random.default_rng(zlib.crc32(np.round(np.array(rect, float), 2).tobytes()))
    ph = rng.uniform(0, 2 * math.pi, 3)
    ring = []
    for i in range(n):
        a = 2 * math.pi * (i + rng.uniform(-0.2, 0.2)) / n
        r = 0.88 + 0.12 * math.sin(2 * a + ph[0]) + 0.08 * math.sin(3 * a + ph[1]) + 0.06 * math.sin(5 * a + ph[2])
        c, sn = math.cos(a), math.sin(a)
        r /= max(abs(c), abs(sn)) ** 0.5
        ring.append((cx + hx * r * c, cz + hz * r * sn))
    for i in range(n):
        (ax, az), (bx, bz) = ring[i], ring[(i + 1) % n]
        poly(m, [(cx, y, cz), (ax, y, az), (bx, y, bz)], CH, UP)


def far_plate(md, rect, h):
    """The wreck's far stand-in: the burnt patch and one low box."""
    x0, x1, z0, z1 = rect
    scorch(md.wreck_far, rect, n=8)
    box(md.wreck_far, x0 + 0.2, x1 - 0.2, 0, h, z0 + 0.2, z1 - 0.2, CH)


def broken_wall(m, p, q, out, H, rng, k, t=0.35, lo=0.22, hi=0.85):
    """A burnt masonry wall from p to q standing in pieces 1 to 3 m long, each with a near-level
    broken top, the next stepped up or down from it; the ends (the corners) stand tallest. Every step
    shows its broken end, so the run reads as fallen courses, never as a saw blade."""
    p, q, out = V(p), V(q), V(out)
    length = float(np.linalg.norm(q - p))
    d = (q - p) / length
    cuts = [0.0]
    while cuts[-1] < length - 1.2:
        cuts.append(cuts[-1] + rng.uniform(1.0, 3.0))
    cuts[-1] = length
    n = len(cuts) - 1
    hs = []
    for i in range(n):
        if i in (0, n - 1):
            hs.append(H * rng.uniform(0.7, 0.95))
        else:
            hs.append(hs[-1] if rng.uniform() < 0.3 else H * rng.uniform(lo, hi))
    for i in range(n):
        a, b = p + d * cuts[i], p + d * cuts[i + 1]
        tilt = rng.uniform(-0.12, 0.12)
        ha, hb = hs[i] + tilt, hs[i] - tilt
        ai, bi = a - out * t, b - out * t
        poly(m, [a, b, b + UP * hb, a + UP * ha], CH if rng.uniform() < 0.25 else k, out)
        poly(m, [ai, bi, bi + UP * hb, ai + UP * ha], CH, -out)
        poly(m, [a + UP * ha, b + UP * hb, bi + UP * hb, ai + UP * ha], CH, UP)
        for e, he, nb, sgn in ((a, ha, hs[i - 1] if i else 0.0, -1), (b, hb, hs[i + 1] if i < n - 1 else 0.0, 1)):
            if he > nb + 0.05:
                base = max(nb - 0.2, 0.0)
                ei = e - out * t
                poly(m, [e + UP * base, ei + UP * base, ei + UP * he, e + UP * he], k, d * sgn)


# Stencil capitals, 5 by 7, the top row first.
GLYPHS = {
    "B": "11110 10001 10001 11110 10001 10001 11110", "H": "10001 10001 10001 11111 10001 10001 10001",
    "L": "10000 10000 10000 10000 10000 10000 11111", "&": "01100 10010 10100 01000 10101 10010 01101",
    ".": "00000 00000 00000 00000 00000 01100 01100", " ": "00000 00000 00000 00000 00000 00000 00000",
    "0": "01110 10001 10011 10101 11001 10001 01110", "1": "00100 01100 00100 00100 00100 00100 01110",
    "2": "01110 10001 00001 00010 00100 01000 11111", "3": "11110 00001 00001 01110 00001 00001 11110",
    "4": "00010 00110 01010 10010 11111 00010 00010", "7": "11111 00001 00010 00100 01000 01000 01000",
    "8": "01110 10001 10001 01110 10001 10001 01110",
}


def lettering(base, lines, cell=14, ink=(0.62, 0.60, 0.54)):
    """base (linear, row 0 at the bottom) cropped to the lines of stencil capitals and painted with
    them, the paint worn off where the photo is dark. The patch it maps onto has the crop's aspect."""
    cols = max(len(s) for s in lines) * 6 + 3
    rows = len(lines) * 10 + 1
    bits = np.zeros((rows, cols))
    for j, s in enumerate(lines):
        x0 = (cols - len(s) * 6 + 1) // 2
        for i, ch in enumerate(s):
            g = np.array([[c == "1" for c in r] for r in GLYPHS[ch].split()], float)
            bits[2 + j * 10:9 + j * 10, x0 + i * 6:x0 + i * 6 + 5] = g
    mask = np.kron(bits, np.ones((cell, cell)))[::-1]
    h, w = mask.shape
    crop = base[:h, :w]
    lum = crop @ np.array((0.2126, 0.7152, 0.0722))
    worn = np.clip((lum / max(float(lum.mean()), 1e-4) - 0.45) / 0.5, 0.0, 1.0) * mask * 0.9
    return crop * (1 - worn[:, :, None]) + np.array(ink) * worn[:, :, None]


def burnt_frame(md, rect, eave, wk, rk, rng, chimney, floor=0.0, stone=None):
    """A frame building burnt out: a corner standing to near the eave, the rest torn low, the
    chimney whole, a roof panel fallen on the rubble, loose boards round it."""
    x0, x1, z0, z1 = rect
    W = md.wreck
    scorch(W, rect, s=1.3)
    if stone is not None:
        for x in (x0 + 0.25, x1 - 0.25):
            for z in (z0 + 0.25, (z0 + z1) / 2, z1 - 0.25):
                box(W, x - 0.25, x + 0.25, 0, max(floor, 0.4), z - 0.25, z + 0.25, stone)
    a = min(3.0, (z1 - z0) * 0.45)
    tall = eave * 0.8
    wall_run(W, (x1, 0, z1 - a), (x1, 0, z1), (1, 0, 0), [0.8, 1.9 + rng.uniform(0, 0.8), tall * 0.75, tall], wk, rng, burnt=0.3)
    wall_run(W, (x1, 0, z1), (x1 - a, 0, z1), (0, 0, 1), [tall, tall * 0.6, 0.6], wk, rng, burnt=0.3)
    low_walls(W, rect, 0.2, 1.1, wk, rng, skip=(1, 2))
    wall_run(W, (x1, 0, z0), (x1, 0, z1 - a), (1, 0, 0), rng.uniform(0.2, 1.1, 4).tolist(), wk, rng)
    wall_run(W, (x1 - a, 0, z1), (x0, 0, z1), (0, 0, 1), rng.uniform(0.2, 1.1, 4).tolist(), wk, rng)
    cx, cz, top = chimney
    box(W, cx - 0.32, cx + 0.32, 0, top, cz - 0.32, cz + 0.32, M["brick"])
    heap(W, CH, (x0 + x1) / 2 - 0.4, (z0 + z1) / 2, min(x1 - x0, z1 - z0) * 0.32, 1.3, rng)
    slab(W, rk, (x1 - x0) * 0.55, (z1 - z0) * 0.4, rot(rng.uniform(-8, 8), rng.uniform(-20, 20), 24),
         ((x0 + x1) / 2 - 0.6, 1.0, (z0 + z1) / 2 + 0.4))
    md.debris += scatter(rng, rect, [wk, rk, CH], 7)
    far_plate(md, rect, 1.0)
    box(md.wreck_far, x1 - 0.3, x1, 0, tall, z1 - a, z1, wk)
    box(md.wreck_far, cx - 0.32, cx + 0.32, 0, top, cz - 0.32, cz + 0.32, M["brick"])
    md.wreck_cols += [col_box(x0, x1, 0, 1.2, z0, z1), col_box(x1 - 0.3, x1, 0, tall, z1 - a, z1),
                      col_box(cx - 0.32, cx + 0.32, 0, top, cz - 0.32, cz + 0.32)]


# ---- the company house: two storeys, four rooms, a full-width porch, on stone piers

HOUSE_PAINTS = {
    "company_house": ("clap_white", "tin", "trim_white", "door_green"),
    "company_house_2": ("clap_ochre", "tarpaper", "trim_brown", "trim_brown"),
    "company_house_3": ("batten_grey", "shingle", "trim_white", "trim_brown"),
}


def company_house(name="company_house"):
    """A two-storey four-room frame house, 7.4 m wide and 5 m deep, the ridge along its width, a
    porch across the front on posts, a brick chimney on the ridge and stone piers under it. Built
    with its depth along X (front +X) and turned."""
    rng = seeded(name)
    wall, roof, trim, leaf = (M[s] for s in HOUSE_PAINTS[name])
    md = Model()
    hd, hw, F = 2.5, 3.7, 0.75
    E, R = F + 5.1, F + 7.0
    prof = [(-hd, F), (hd, F), (hd, E), (0, R), (-hd, E)]
    n = md.near
    prism(n, prof, -hw, hw, wall, None)
    gable_roof(n, hd, E, R, -hw, hw, roof, over=0.35)
    box(n, -hd + 0.15, hd - 0.15, 0, F, -hw + 0.15, hw - 0.15, CH, top=False)
    for x in (-hd + 0.22, hd - 0.22):
        for z in (-hw + 0.22, 0.0, hw - 0.22):
            box(n, x - 0.25, x + 0.25, 0, F, z - 0.25, z + 0.25, M["stone"])
    for x in (-hd, hd):
        for z in (-hw, hw):
            box(n, x - 0.07, x + 0.07, F, E, z - 0.07, z + 0.07, trim)
    for s in (-1, 1):
        obox(n, (s * hd, F + 2.55, 0), (s, 0, 0), -hw, hw, 0, 0.16, 0, 0.04, trim)
        obox(n, (0, F + 2.55, s * hw), (0, 0, s), -hd, hd, 0, 0.16, 0, 0.04, trim)
    box(n, -0.32, 0.32, R - 1.1, R + 1.0, 0.9 - 0.32, 0.9 + 0.32, M["brick"])
    box(n, -0.4, 0.4, R + 1.0, R + 1.12, 0.9 - 0.4, 0.9 + 0.4, M["concrete"])
    g1, g2 = F + 1.45, F + 3.95
    door(n, (hd, F, -0.6), (1, 0, 0), 0.9, 2.1, leaf, trim)
    for z, y in ((1.8, g1), (-2.4, g1), (1.8, g2), (-1.8, g2)):
        window(n, (hd, y, z), (1, 0, 0), 0.8, 1.35, trim, GL)
    door(n, (-hd, F, 1.6), (-1, 0, 0), 0.85, 2.0, leaf, trim)
    for z, y in ((-1.6, g1), (1.8, g2), (-1.8, g2)):
        window(n, (-hd, y, z), (-1, 0, 0), 0.8, 1.35, trim, GL)
    for s in (-1, 1):
        window(n, (0.8 * s, g1, s * hw), (0, 0, s), 0.8, 1.35, trim, GL)
        window(n, (-0.6 * s, g2, s * hw), (0, 0, s), 0.8, 1.35, trim, GL)
        window(n, (0, E + 0.75, s * hw), (0, 0, s), 0.55, 0.7, trim, GL, panes=(1, 1))
    # The porch: a deck on piers, four posts, a shed roof off the wall, railings and front steps.
    px = hd + 2.0
    box(n, hd, px, F - 0.16, F, -hw + 0.2, hw - 0.2, TM, bottom=True)
    for z in (-hw + 0.45, 0.0, hw - 0.45):
        box(n, px - 0.4, px - 0.1, 0, F - 0.16, z - 0.15, z + 0.15, M["stone"])
    posts = (-hw + 0.35, -0.8, 0.8, hw - 0.35)
    for z in posts:
        box(n, px - 0.22, px - 0.08, F, F + 2.62, z - 0.07, z + 0.07, trim)
    lo, hi = F + 2.55, F + 2.95
    over = (px + 0.25, lo - 0.05)
    pts = [(hd, hi, -hw + 0.1), (over[0], over[1], -hw + 0.1), (over[0], over[1], hw - 0.1), (hd, hi, hw - 0.1)]
    poly(n, pts, roof, (0.15, 1, 0))
    poly(n, [(p[0], p[1] - 0.1, p[2]) for p in pts], TM, (-0.15, -1, 0))
    box(n, px - 0.22, over[0], lo - 0.25, lo - 0.05, -hw + 0.1, hw - 0.1, trim, bottom=True)
    railing(n, (px - 0.15, F, -hw + 0.35), (px - 0.15, F, -0.8), 0.85, trim)
    railing(n, (px - 0.15, F, 0.8), (px - 0.15, F, hw - 0.35), 0.85, trim)
    for s in (-1, 1):
        railing(n, (hd + 0.1, F, s * (hw - 0.35)), (px - 0.15, F, s * (hw - 0.35)), 0.85, trim)
    stairs(n, (px, 0, 0), (1, 0, 0), 1.4, F, 3, TM)
    box(n, -hd - 1.0, -hd, F - 0.16, F, 1.0, 2.2, TM, bottom=True)
    stairs(n, (-hd - 1.0, 0, 1.6), (-1, 0, 0), 1.1, F, 3, TM)
    # Far: the block, the porch's box and the chimney.
    prism(md.far, [(-hd, 0), (hd, 0), (hd, E), (0, R), (-hd, E)], -hw, hw, wall, roof)
    box(md.far, hd, px, 0, F + 2.8, -hw + 0.2, hw - 0.2, wall, top=False)
    poly(md.far, [(hd, F + 2.8, -hw + 0.2), (px, F + 2.8, -hw + 0.2), (px, F + 2.8, hw - 0.2), (hd, F + 2.8, hw - 0.2)], roof, UP)
    box(md.far, -0.32, 0.32, R - 0.6, R + 1.0, 0.9 - 0.32, 0.9 + 0.32, M["brick"])
    md.cols += [col_prism([(-hd, 0), (hd, 0), (hd, E), (0, R), (-hd, E)], -hw, hw),
                col_box(hd, px + 0.3, 0, F + 2.95, -hw, hw), col_box(-0.32, 0.32, R - 1.1, R + 1.12, 0.58, 1.22)]
    burnt_frame(md, (-hd, hd, -hw, hw), E, M["clap_white"], M["tin"], rng, (0, 0.9, R + 1.0), F, M["stone"])
    slab(md.wreck, M["tin"], 2.0, 6.4, rot(0, 0, -18), (hd + 1.1, 0.6, 0))
    return md.turn(-90)


# ---- shared pieces of the larger models

def bounds(m):
    pts = np.array([p for pts, _, _ in m.faces for p in pts])
    return pts.min(axis=0), pts.max(axis=0)


def lay(src, R, at=(0, 0, 0), sink=0.05):
    """src turned by R about the origin and set down with its lowest point sink under the ground,
    then moved by at across it."""
    m = moved(src, R)
    lo, _ = bounds(m)
    return moved(m, None, (at[0], at[1] - lo[1] - sink, at[2]))


def tub(m, x0, x1, y0, y1, z0, z1, k, t=0.1, floor=None, floor_k=None, rim_k=None):
    """An open-topped box: its outer sides and bottom, the inner sides facing in, the rim, and an
    inner floor at the height floor (y0 + t when None)."""
    box(m, x0, x1, y0, y1, z0, z1, k, top=False, bottom=True)
    a0, a1, c0, c1 = x0 + t, x1 - t, z0 + t, z1 - t
    f = y0 + t if floor is None else floor
    poly(m, [(a0, f, c0), (a0, f, c1), (a0, y1, c1), (a0, y1, c0)], k, (1, 0, 0))
    poly(m, [(a1, f, c0), (a1, f, c1), (a1, y1, c1), (a1, y1, c0)], k, (-1, 0, 0))
    poly(m, [(a0, f, c0), (a1, f, c0), (a1, y1, c0), (a0, y1, c0)], k, (0, 0, 1))
    poly(m, [(a0, f, c1), (a1, f, c1), (a1, y1, c1), (a0, y1, c1)], k, (0, 0, -1))
    poly(m, [(a0, f, c0), (a1, f, c0), (a1, f, c1), (a0, f, c1)], k if floor_k is None else floor_k, UP)
    r = k if rim_k is None else rim_k
    poly(m, [(x0, y1, z0), (x1, y1, z0), (a1, y1, c0), (a0, y1, c0)], r, UP)
    poly(m, [(x1, y1, z0), (x1, y1, z1), (a1, y1, c1), (a1, y1, c0)], r, UP)
    poly(m, [(x1, y1, z1), (x0, y1, z1), (a0, y1, c1), (a1, y1, c1)], r, UP)
    poly(m, [(x0, y1, z1), (x0, y1, z0), (a0, y1, c0), (a0, y1, c1)], r, UP)


def ridge_roof(m, x0, x1, hz, eave, ridge, k, over=0.4, ends=None, zc=0.0):
    """A gable roof with its ridge along X over a building hz either side of z = zc, and the gable
    end triangles in ends (none when None)."""
    r = Mesh()
    gable_roof(r, hz, eave, ridge, x0, x1, k, over)
    if ends is not None:
        for x, s in ((x0, -1), (x1, 1)):
            poly(r, [(-hz, eave, x), (hz, eave, x), (0, ridge, x)], ends, (0, 0, s))
    put(m, r, rot(ry=90), (0, 0, zc))


def burnt_masonry(md, rect, H, wk, rk, rng, far_h=None):
    """A masonry building burnt out: its walls broken down in steps to between a fifth and most of
    their height, the roof fallen in (one span still leaning on a wall, the rest down on the rubble),
    brick and char heaped inside."""
    x0, x1, z0, z1 = rect
    W = md.wreck
    scorch(W, rect, s=1.25)
    for p, q, out in K.sides(rect):
        broken_wall(W, p, q, out, H, rng, wk)
    cx, cz, r = (x0 + x1) / 2, (z0 + z1) / 2, min(x1 - x0, z1 - z0) * 0.3
    heap(W, wk, cx - r * 0.5, cz, r, 2.2, rng)
    heap(W, CH, cx + r * 0.6, cz + r * 0.3, r * 0.8, 1.6, rng)
    # The leaning span: its low edge on the floor, its high edge on the +X wall at about half height.
    a = math.radians(28)
    sx = min(H * 0.5 / math.sin(a), (x1 - x0) * 0.6)
    slab(W, rk, sx, (z1 - z0) * 0.45, rot(rng.uniform(-4, 4), 0, 28),
         (x1 - 0.4 - sx / 2 * math.cos(a), sx / 2 * math.sin(a) + 0.15, cz + (z1 - z0) * 0.2))
    slab(W, rk, (x1 - x0) * 0.45, (z1 - z0) * 0.4, rot(rng.uniform(-10, 10), 25, rng.uniform(-14, -6)),
         (cx - r * 0.4, 1.4, cz - (z1 - z0) * 0.22))
    md.debris += scatter(rng, rect, [rk, TM, CH], 8)
    h = far_h or H * 0.5
    scorch(md.wreck_far, rect)
    t = 0.35
    for a in (x0, x1 - t):
        box(md.wreck_far, a, a + t, 0, h, z0, z1, wk)
        md.wreck_cols.append(col_box(a, a + t, 0, h, z0, z1))
    for c in (z0, z1 - t):
        box(md.wreck_far, x0 + t, x1 - t, 0, h, c, c + t, wk)
        md.wreck_cols.append(col_box(x0 + t, x1 - t, 0, h, c, c + t))
    md.wreck_cols.append(col_box(x0 + t, x1 - t, 0, 1.8, z0 + t, z1 - t))


# ---- the company store: brick, two storeys, flat roof behind a parapet, a porch and a loading dock

def company_store():
    """A brick store 18 m deep and 14 m wide, a porch across the front, a loading dock on the left.
    Built with its depth along X (front +X) and turned."""
    rng = seeded("company_store")
    md = Model()
    n = md.near
    hd, hw, H, P = 9.0, 7.0, 8.6, 9.3
    BR, TR, TW = M["brick"], M["trim_brown"], M["trim_white"]
    box(n, -hd, hd, 0, H, -hw, hw, BR, top=False)
    tub(n, -hd, hd, H, P, -hw, hw, BR, t=0.3, floor=H, floor_k=M["tarpaper"], rim_k=M["concrete"])
    obox(n, (hd, H - 0.5, 0), (1, 0, 0), -hw, hw, 0, 0.3, 0, 0.12, M["concrete"])
    box(n, -2.0, -1.2, P, P + 1.4, -4.0, -3.2, BR)
    # The storefront: two display windows and a double door under a painted sign board.
    for z in (-4.0, 4.0):
        window(n, (hd, 2.1, z), (1, 0, 0), 3.0, 2.4, TR, GL, panes=(3, 1))
        obox(n, (hd, 0.6, z), (1, 0, 0), -1.7, 1.7, 0, 0.3, 0, 0.12, M["concrete"])
    door(n, (hd, 0.6, 0), (1, 0, 0), 1.8, 2.5, M["door_green"], TR)
    obox(n, (hd, 4.0, 0), (1, 0, 0), -5.6, 5.6, 0, 1.0, 0, 0.1, TR)
    for z in (-5.2, -2.6, 0.0, 2.6, 5.2):
        window(n, (hd, 6.1, z), (1, 0, 0), 1.0, 1.7, TW, GL)
    for s in (-1, 1):
        for x in (-6.5, -2.5, 1.5, 5.5):
            window(n, (x, 6.1, s * hw), (0, 0, s), 1.0, 1.7, TW, GL)
        if s > 0:
            for x in (-6.5, -2.5, 1.5, 5.5):
                window(n, (x, 2.2, s * hw), (0, 0, s), 1.1, 1.8, TW, GL)
    for z in (-4.0, 0.0, 4.0):
        window(n, (-hd, 6.1, z), (-1, 0, 0), 1.0, 1.7, TW, GL)
    door(n, (-hd, 0, 2.5), (-1, 0, 0), 1.0, 2.2, TR, TW)
    # The porch: a deck, posts and a tin shed roof off the wall.
    px = hd + 2.8
    box(n, hd, px, 0, 0.6, -hw + 0.3, hw - 0.3, TM)
    stairs(n, (px, 0, 0), (1, 0, 0), 3.0, 0.6, 2, TM)
    for z in (-hw + 0.5, -2.4, 2.4, hw - 0.5):
        box(n, px - 0.32, px - 0.12, 0.6, 3.5, z - 0.1, z + 0.1, TR)
    pts = [(hd, 3.9, -hw + 0.2), (px + 0.3, 3.45, -hw + 0.2), (px + 0.3, 3.45, hw - 0.2), (hd, 3.9, hw - 0.2)]
    poly(n, pts, M["tin"], (0.15, 1, 0))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in pts], TM, (-0.15, -1, 0))
    box(n, px - 0.35, px + 0.3, 3.25, 3.5, -hw + 0.2, hw - 0.2, TR, bottom=True)
    # The loading dock on the left (-Z) side, under its own shed roof.
    dz = -hw - 2.6
    box(n, -6.0, 2.0, 0, 1.2, dz, -hw, M["concrete"])
    door(n, (-2.0, 1.2, -hw), (0, 0, -1), 2.4, 2.6, M["oxide"], TR)
    pts = [(-6.2, 4.4, -hw), (2.2, 4.4, -hw), (2.2, 3.8, dz - 0.3), (-6.2, 3.8, dz - 0.3)]
    poly(n, pts, M["tin"], (0, 1, -0.2))
    poly(n, [(p[0], p[1] - 0.08, p[2]) for p in pts], TM, (0, -1, 0.2))
    for x in (-5.8, 1.8):
        box(n, x - 0.1, x + 0.1, 1.2, 3.85, dz + 0.1, dz + 0.3, TM)
    # Far: the block, the porch roof's box and the dock.
    f = md.far
    box(f, -hd, hd, 0, P, -hw, hw, BR, top=False)
    poly(f, [(-hd, P, -hw), (hd, P, -hw), (hd, P, hw), (-hd, P, hw)], M["tarpaper"], UP)
    box(f, hd, px, 0, 3.7, -hw + 0.3, hw - 0.3, BR, top=False)
    poly(f, [(hd, 3.7, -hw + 0.3), (px, 3.7, -hw + 0.3), (px, 3.7, hw - 0.3), (hd, 3.7, hw - 0.3)], M["tin"], UP)
    box(f, -6.0, 2.0, 0, 1.2, dz, -hw, M["concrete"])
    md.cols += [col_box(-hd, hd, 0, P, -hw, hw), col_box(hd, px + 0.3, 0, 3.9, -hw, hw),
                col_box(-6.2, 2.2, 0, 4.4, dz - 0.3, -hw)]
    burnt_masonry(md, (-hd, hd, -hw, hw), P, BR, M["tarpaper"], rng)
    W = md.wreck
    box(W, -6.0, 2.0, 0, 1.2, dz, -hw, M["concrete"])
    # The porch: its deck burnt low, two posts still up (one leaning), its tin roof down in front.
    box(W, hd, px, 0, 0.35, -hw + 0.3, hw - 0.3, CH)
    box(W, px - 0.32, px - 0.12, 0.35, 3.5, -2.5, -2.3, TR)
    beam(W, (px - 0.22, 0.35, 2.4), (px + 0.4, 3.0, 2.0), CH, 0.2)
    slab(W, M["tin"], 3.0, 2 * hw - 1.5, rot(0, 6, -12), (px + 1.5, 0.55, 0.3))
    return md.turn(-90)


# ---- the church: a frame nave, a front bell tower with a spire

def church():
    """A white frame church, the nave 8.4 m wide and 14.5 m long, a square tower on the front with a
    louvred belfry and a shingled spire whose cross stands 23 m up. Front +Z."""
    rng = seeded("church")
    md = Model()
    n = md.near
    hw, z0, z1 = 4.2, -7.5, 7.0
    F, E, R = 0.6, 6.2, 10.0
    WL, SH, TW = M["clap_white"], M["shingle"], M["trim_white"]
    prof = [(-hw, F), (hw, F), (hw, E), (0, R), (-hw, E)]
    prism(n, prof, z0, z1, WL, None)
    gable_roof(n, hw, E, R, z0, z1, SH, over=0.4)
    box(n, -hw + 0.05, hw - 0.05, 0, F, z0 + 0.05, z1 - 0.05, M["stone"], top=False)
    for x in (-hw, hw):
        for z in (z0, z1):
            box(n, x - 0.08, x + 0.08, F, E, z - 0.08, z + 0.08, TW)
    for s in (-1, 1):
        for z in (-5.3, -2.2, 0.9, 4.0):
            window(n, (s * hw, F + 2.7, z), (s, 0, 0), 1.1, 2.8, TW, GL, panes=(2, 3))
    box(n, -0.3, 0.3, R - 1.6, R + 0.9, -6.9, -6.3, M["brick"])
    # The tower: a clapboard shaft, the belfry with louvred openings, the spire and its cross.
    tz0, tz1, tc = z1, z1 + 3.4, z1 + 1.7
    box(n, -1.7, 1.7, 0, 13.0, tz0, tz1, WL, top=False)
    box(n, -1.85, 1.85, 12.8, 13.1, tz0 - 0.15, tz1 + 0.15, TW, bottom=True)
    box(n, -1.45, 1.45, 13.1, 15.6, tz0 + 0.25, tz1 - 0.25, TW, top=False)
    for out, c in (((0, 0, 1), (0, 14.3, tz1 - 0.25)), ((0, 0, -1), (0, 14.3, tz0 + 0.25)),
                   ((1, 0, 0), (1.45, 14.3, tc)), ((-1, 0, 0), (-1.45, 14.3, tc))):
        K.face_on(n, c, out, -0.8, 0.8, -0.95, 0.95, BK)
        for i in range(5):
            obox(n, c, out, -0.8, 0.8, -0.85 + i * 0.38, -0.75 + i * 0.38, 0, 0.06, TW)
    box(n, -1.6, 1.6, 15.6, 15.85, tz0 + 0.1, tz1 - 0.1, TW, bottom=True)
    cylinder(n, 0, tc, 2.05, 15.85, 16.0, 4, SH, top=SH, cone=6.0, phase=45)
    beam(n, (0, 21.9, tc), (0, 23.4, tc), TW, 0.12)
    beam(n, (-0.45, 22.9, tc), (0.45, 22.9, tc), TW, 0.12)
    door(n, (0, F, tz1), (0, 0, 1), 1.5, 2.7, M["trim_brown"], TW)
    stairs(n, (0, 0, tz1), (0, 0, 1), 2.4, F, 3, M["stone"])
    window(n, (0, 6.8, tz1), (0, 0, 1), 0.9, 1.6, TW, GL, panes=(2, 2))
    window(n, (0, 10.2, tz1), (0, 0, 1), 0.7, 1.0, TW, GL, panes=(1, 1))
    # Far: the nave block, the tower and the spire.
    f = md.far
    prism(f, [(-hw, 0), (hw, 0), (hw, E), (0, R), (-hw, E)], z0, z1, WL, SH)
    box(f, -1.7, 1.7, 0, 15.85, tz0, tz1, WL, top=False)
    cylinder(f, 0, tc, 2.05, 15.85, 16.0, 4, SH, top=SH, cone=6.0, phase=45)
    spire = moved(col_frustum(1.45, 0.05, 15.6, 22.0), None, (0, 0, tc))
    md.cols += [col_prism([(-hw, 0), (hw, 0), (hw, E), (0, R), (-hw, E)], z0, z1),
                col_box(-1.85, 1.85, 0, 15.85, tz0, tz1), spire]
    burnt_frame(md, (-hw, hw, z0, z1), E, WL, SH, rng, (0, -6.6, R * 0.75), F, M["stone"])
    # The tower burnt to a stump, its spire fallen beside the nave and the bell in the ashes.
    W = md.wreck
    for p, q, out in K.sides((-1.7, 1.7, tz0, tz1)):
        wall_run(W, p, q, out, rng.uniform(1.5, 5.5, 3).tolist(), WL, rng)
    sp = Mesh()
    cylinder(sp, 0, 0, 2.05, 0, 0.15, 4, CH, top=SH, cone=6.0, phase=45)
    put(W, lay(sp, rot(rz=96, ry=25), (hw + 3.5, 0, 3.0)))
    cylinder(W, 1.0, tc + 2.6, 0.45, 0.0, 0.7, 8, ST, top=ST)
    box(md.wreck_far, -1.7, 1.7, 0, 4.5, tz0, tz1, CH)
    md.wreck_cols.append(col_box(-1.7, 1.7, 0, 4.5, tz0, tz1))
    return md


# ---- the depot: a frame station with deep bracketed eaves, an operator's bay and a freight platform

def depot():
    """A board-and-batten depot 18 m long and 6.6 m deep under a slate roof with 1.4 m eaves on
    brackets, the operator's bay window on the track side, a timber platform round it running on as
    a freight platform. Built with its depth along X (the track side +X) and turned."""
    rng = seeded("depot")
    md = Model()
    n = md.near
    hd, hw, F = 3.3, 9.0, 0.45
    E, R = F + 3.9, F + 6.3
    WL, RF, TR = M["batten_buff"], M["slate"], M["trim_brown"]
    prof = [(-hd, F), (hd, F), (hd, E), (0, R), (-hd, E)]
    prism(n, prof, -hw, hw, WL, None)
    gable_roof(n, hd, E, R, -hw, hw, RF, over=1.4)
    box(n, -hd - 1.6, hd + 3.4, 0, F, -hw - 7.0, hw + 1.6, TM)
    for x in (-hd, hd):
        for z in (-hw, hw):
            box(n, x - 0.08, x + 0.08, F, E, z - 0.08, z + 0.08, TR)
    for s in (-1, 1):
        for z in np.linspace(-hw + 0.4, hw - 0.4, 7):
            beam(n, (s * hd, E - 1.1, z), (s * (hd + 1.15), E - 0.25, z), TR, 0.12)
            beam(n, (s * hd, E - 0.25, z), (s * (hd + 1.25), E - 0.25, z), TR, 0.14)
    # The track side: the operator's bay in the middle, a door and two windows either side of it.
    box(n, hd, hd + 1.0, F, E - 0.5, -1.5, 1.5, WL, top=False)
    poly(n, [(hd, E - 0.5, -1.6), (hd + 1.1, E - 0.5, -1.6), (hd + 1.1, E - 0.5, 1.6), (hd, E - 0.5, 1.6)], RF, UP)
    window(n, (hd + 1.0, F + 1.9, 0), (1, 0, 0), 1.6, 1.6, TR, GL, panes=(3, 2))
    for s in (-1, 1):
        window(n, (hd + 0.5, F + 1.9, s * 1.5), (0, 0, s), 0.6, 1.6, TR, GL, panes=(1, 2))
        door(n, (hd, F, s * 3.4), (1, 0, 0), 1.0, 2.3, M["door_green"], TR)
        window(n, (hd, F + 1.6, s * 5.6), (1, 0, 0), 0.9, 1.6, TR, GL)
        window(n, (hd, F + 1.6, s * 7.6), (1, 0, 0), 0.9, 1.6, TR, GL)
        obox(n, (0, E + 0.6, s * hw), (0, 0, s), -1.8, 1.8, 0, 0.6, 0, 0.08, M["trim_white"])
    for z in (-6.5, -2.0, 2.0, 6.5):
        window(n, (-hd, F + 1.6, z), (-1, 0, 0), 0.9, 1.6, TR, GL)
    door(n, (-hd, F, 4.5), (-1, 0, 0), 1.0, 2.3, M["door_green"], TR)
    door(n, (0, F, -hw), (0, 0, -1), 2.4, 2.8, M["oxide"], TR)
    box(n, -1.1, -0.5, R - 1.4, R + 0.9, 1.7, 2.3, M["brick"])
    # Far: the block under its roof, the platform.
    f = md.far
    prism(f, [(-hd - 1.4, E - 0.7), (0, R), (hd + 1.4, E - 0.7)], -hw - 1.4, hw + 1.4, RF, RF, end=RF, bottom=True)
    box(f, -hd, hd, 0, E - 0.7, -hw, hw, WL, top=False)
    box(f, -hd - 1.6, hd + 3.4, 0, F, -hw - 7.0, hw + 1.6, TM)
    md.cols += [col_prism([(-hd, 0), (hd, 0), (hd, E), (0, R), (-hd, E)], -hw, hw),
                col_box(-hd - 1.6, hd + 3.4, 0, F, -hw - 7.0, hw + 1.6)]
    burnt_frame(md, (-hd, hd, -hw, hw), E, WL, RF, rng, (-0.8, 2.0, R - 0.5))
    box(md.wreck, -hd - 1.6, hd + 3.4, 0, F, -hw - 7.0, -hw - 1.0, TM)
    box(md.wreck, hd + 0.2, hd + 3.4, 0, F, -hw, hw + 1.6, TM)
    return md.turn(-90)


# ---- the water tower: a wooden tank on a timber trestle, with its spout for the locomotives

def water_tower():
    """A stave tank 7.2 m across and 4.8 m tall with steel hoops and a conical tin roof, on four
    battered timber legs 8.2 m high with braced bents between them, a ladder and a drop spout."""
    rng = seeded("water_tower")
    md = Model()
    n = md.near
    Rt, y0, y1 = 3.6, 8.2, 13.0
    SV = M["staves"]
    cylinder(n, 0, 0, Rt, y0, y1, 20, SV, bottom=SV)
    cylinder(n, 0, 0, Rt + 0.2, y1, y1 + 0.12, 20, M["tin"], top=M["tin"], cone=1.5)
    for y in (8.6, 9.6, 10.6, 11.6, 12.5):
        cylinder(n, 0, 0, Rt + 0.03, y, y + 0.07, 20, ST)
    box(n, -3.9, 3.9, y0 - 0.3, y0, -3.9, 3.9, TM, bottom=True)
    foot, head = 3.2, 2.5
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for sx, sz in corners:
        beam(n, (sx * foot, 0.45, sz * foot), (sx * head, y0 - 0.3, sz * head), TM, 0.36)
        box(n, sx * foot - 0.4, sx * foot + 0.4, 0, 0.5, sz * foot - 0.4, sz * foot + 0.4, M["concrete"])
    for i in range(4):
        (ax, az), (bx, bz) = corners[i], corners[(i + 1) % 4]
        prev = None
        for y in (0.45, 3.0, 5.6, y0 - 0.3):
            s = foot + (head - foot) * (y - 0.45) / (y0 - 0.75)
            a, b = (ax * s, y, az * s), (bx * s, y, bz * s)
            if y > 0.5:
                beam(n, a, b, TM, 0.22)
            if prev is not None:
                beam(n, prev[0], b, TM, 0.16)
                beam(n, prev[1], a, TM, 0.16)
            prev = (a, b)
    # The spout on its pivot, raised, and the ladder up a leg and the tank side.
    beam(n, (Rt, 9.2, 0), (Rt + 2.4, 7.0, 0), ST, 0.34)
    box(n, Rt - 0.1, Rt + 0.35, 9.0, 9.5, -0.2, 0.2, ST, bottom=True)
    beam(n, (Rt + 2.4, 7.0, 0), (Rt + 0.2, y1 + 0.5, 0), ST, 0.03)
    for x in (-0.25, 0.25):
        beam(n, (x, y0, -Rt - 0.15), (x, y1 + 0.3, -Rt - 0.15), TM, 0.07)
        beam(n, (x, 0.0, -foot - 0.2), (x, y0 - 0.3, -head - 0.2), TM, 0.07)
    for y in np.arange(y0 + 0.35, y1 + 0.2, 0.42):
        beam(n, (-0.25, y, -Rt - 0.15), (0.25, y, -Rt - 0.15), TM, 0.05)
    # Far: the tank, its roof and the four legs.
    f = md.far
    cylinder(f, 0, 0, Rt, y0 - 0.3, y1, 8, SV, bottom=SV, phase=22.5)
    cylinder(f, 0, 0, Rt + 0.2, y1, y1 + 0.12, 8, M["tin"], top=M["tin"], cone=1.5, phase=22.5)
    for sx, sz in corners:
        beam(f, (sx * foot, 0, sz * foot), (sx * head, y0 - 0.3, sz * head), TM, 0.5)
    md.cols += [col_cyl(0, 0, Rt + 0.2, y0 - 0.3, y1 + 0.12, 8, cone=1.5), col_frustum(foot + 0.3, head + 0.3, 0, y0 - 0.3)]
    # The wreck: each leg buckled at a knee and folded down, the tank fallen on its side and split, a
    # third of its staves sprung loose with two hoops, the roof cone down upside down.
    W = md.wreck
    scorch(W, (-4.5, 4.5, -4.5, 4.5), s=1.6)
    for sx, sz in corners:
        k = CH if rng.uniform() < 0.4 else TM
        knee = (sx * (foot + 0.5), rng.uniform(2.4, 4.2), sz * (foot + 0.5))
        beam(W, (sx * foot, 0.45, sz * foot), knee, k, 0.36)
        a = math.atan2(sz, sx) + rng.uniform(-0.6, 0.6)
        reach = rng.uniform(2.6, 3.8)
        beam(W, knee, (knee[0] + math.cos(a) * reach, 0.2, knee[2] + math.sin(a) * reach), k, 0.34)
        box(W, sx * foot - 0.4, sx * foot + 0.4, 0, 0.5, sz * foot - 0.4, sz * foot + 0.4, M["concrete"])
    for i in range(3):
        a = rng.uniform(0, 2 * math.pi)
        put(W, plank(TM if i else CH, rng.uniform(3.5, 5.0), 0.22, 0.22, rot(0, math.degrees(a), rng.uniform(-6, 6)),
                     (math.cos(a) * 1.5, 0.12, math.sin(a) * 1.5)))
    # The shell: 13 of the 20 staves, each with its inner face (an open drum seen through its end needs
    # one, or its far wall faces away and is culled), torn at the open end, three hoops still on it.
    shell, n, h = Mesh(), 20, y1 - y0
    for i in range(13):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        top = h * rng.uniform(0.7, 1.0)
        pa, pb = (Rt * math.cos(a0), Rt * math.sin(a0)), (Rt * math.cos(a1), Rt * math.sin(a1))
        quad = [(pa[0], 0, pa[1]), (pb[0], 0, pb[1]), (pb[0], top, pb[1]), (pa[0], top, pa[1])]
        mid = ((pa[0] + pb[0]) / 2, 0, (pa[1] + pb[1]) / 2)
        poly(shell, quad, SV if rng.uniform() < 0.7 else CH, mid)
        poly(shell, [(x * 0.97, y, z * 0.97) for x, y, z in quad], CH, (-mid[0], 0, -mid[2]))
        for y in (0.4, 1.6, 2.8):
            ring = [(x * 1.01, y, z * 1.01) for x, _, z in quad[:2]]
            poly(shell, ring + [(x, y + 0.08, z) for x, _, z in ring[::-1]], ST, mid)
    # Turned so the split (the missing staves, round 300 degrees) faces up once it lies on its side.
    put(W, lay(moved(shell, rot(ry=-63)), rot(rz=88, ry=35), (4.2, 0, 3.6), sink=0.4))
    for i in range(7):
        a = rng.uniform(-0.4, 2.2)
        put(W, plank(SV if i % 3 else CH, h * rng.uniform(0.6, 1.0), 0.32, 0.08,
                     rot(rng.uniform(-4, 4), math.degrees(a) + rng.uniform(-30, 30), rng.uniform(-8, 8)),
                     (4.0 + math.cos(a) * rng.uniform(3.6, 6.0), 0.1, 3.4 - math.sin(a) * rng.uniform(3.6, 6.0))))
    for c, sq in (((-1.5, 4.2), (1.0, 0.7)), ((2.0, -4.0), (0.8, 1.0))):
        hoop = [(c[0] + Rt * sq[0] * math.cos(2 * math.pi * i / 16), c[1] + Rt * sq[1] * math.sin(2 * math.pi * i / 16))
                for i in range(16)]
        for i in range(16):
            (ax, az), (bx, bz) = hoop[i], hoop[(i + 1) % 16]
            poly(W, [(ax, 0.08, az), (bx, 0.08, bz), (bx, 0.16, bz), (ax, 0.16, az)], ST,
                 ((ax + bx) / 2 - c[0], 0, (az + bz) / 2 - c[1]))
    cone = Mesh()
    cylinder(cone, 0, 0, Rt + 0.2, 0, 0.12, 12, M["tin"], top=M["tin"], cone=1.5, bottom=CH)
    put(W, lay(cone, rot(rx=165, ry=20), (-5.0, 0, 2.5), sink=0.1))
    md.debris += scatter(rng, (-4, 4, -4, 4), [SV, TM, CH], 8)
    scorch(md.wreck_far, (-4.5, 4.5, -4.5, 4.5), s=1.6, n=8)
    tf = Mesh()
    cylinder(tf, 0, 0, Rt, 0, h, 8, SV)
    put(md.wreck_far, lay(tf, rot(rz=88, ry=35), (4.2, 0, 3.6), sink=0.4))
    for sx, sz in corners:
        beam(md.wreck_far, (sx * foot, 0, sz * foot), (sx * (foot + 0.5), 3.2, sz * (foot + 0.5)), TM, 0.45)
    lo, hi = bounds(lay(tf, rot(rz=88, ry=35), (4.2, 0, 3.6), sink=0.4))
    md.wreck_cols += [col_box(lo[0], hi[0], 0, hi[1], lo[2], hi[2]), col_box(-3.8, 3.8, 0, 3.6, -3.8, 3.8)]
    return md


# ---- the mine: the tipple, the headframe with its hoist house, and the powerhouse with its stack

# Three files, each centred on its own origin so each stands, burns and falls alone, placed about one
# point (the tipple's middle) at these (x, z) offsets. GeneratedKits.Groups["mine"] holds the same.
MINE = {"tipple": (0.0, 0.0), "headframe": (-8.0, -84.0), "powerhouse": (26.0, -112.0)}
# The loading tracks under the tipple, along X.
TRACKS = (-4.65, 0.0, 4.65)
# The powerhouse stack's mouth in the powerhouse's frame, written as its file's smoke0 node.
STACK_TOP = (14.5, 42.0, 0.0)


def frustum(m, cx, cz, r0, r1, y0, y1, n, k, top=None, phase=0.0, tops=None):
    """An n-sided frustum about the vertical through (cx, cz), r0 at y0 to r1 at y1, a flat cap in
    top, per-corner top heights tops (a torn top)."""
    ang = [math.radians(phase) + 2 * math.pi * i / n for i in range(n)]
    hs = tops or [y1] * n
    ring = [(math.cos(a), math.sin(a)) for a in ang]
    for i in range(n):
        j = (i + 1) % n
        (ca, sa), (cb_, sb) = ring[i], ring[j]
        ra, rb = r0 + (r1 - r0) * (hs[i] - y0) / (y1 - y0), r0 + (r1 - r0) * (hs[j] - y0) / (y1 - y0)
        pts = [(cx + r0 * ca, y0, cz + r0 * sa), (cx + r0 * cb_, y0, cz + r0 * sb),
               (cx + rb * cb_, hs[j], cz + rb * sb), (cx + ra * ca, hs[i], cz + ra * sa)]
        poly(m, pts, k, ((ca + cb_) / 2, (r0 - r1) / (y1 - y0) * 0.5, (sa + sb) / 2))
    if top is not None:
        poly(m, [(cx + r1 * c, y1, cz + r1 * s) for c, s in ring], top, UP)


def tower_bent(m, c, across, top, half, k, t=0.32, batter=0.06, step=4.5, feet=True):
    """A battered trestle bent standing at c (x, z) across the horizontal unit vector across: two
    posts from the ground to top, half apart from c at the top and spread by batter per metre below
    it, ties every step metres and an X brace in each panel."""
    c, a = V((c[0], 0.0, c[1])), V(across)

    def at(y, s):
        return c + a * s * (half + batter * (top - y)) + UP * y
    for s in (-1, 1):
        beam(m, at(0.4, s), at(top, s), k, t)
        if feet:
            f = at(0.0, s)
            box(m, f[0] - 0.45, f[0] + 0.45, 0, 0.45, f[2] - 0.45, f[2] + 0.45, M["concrete"])
    levels = [0.4] + list(np.arange(0.4 + step, top - 1.5, step)) + [top]
    for y0, y1 in zip(levels, levels[1:]):
        beam(m, at(y1, -1), at(y1, 1), k, t * 0.75)
        beam(m, at(y0, -1), at(y1, 1), k, t * 0.55)
        beam(m, at(y0, 1), at(y1, -1), k, t * 0.55)


def frame_along(p, q):
    """The unit run from p to q, its level side vector and its up vector."""
    p, q = V(p), V(q)
    d = (q - p) / np.linalg.norm(q - p)
    side = np.cross(UP, d)
    side /= np.linalg.norm(side)
    return d, side, np.cross(d, side)


def truss_run(m, p, q, w, h, k, panel=3.5, t=0.12, chords=True):
    """A Warren truss on both sides of a run from p to q (the floor's centre line), w wide and h
    deep: the chords along its four edges, a post and a diagonal in each panel, a cross tie under each
    post."""
    p, q = V(p), V(q)
    d, side, up = frame_along(p, q)
    length = float(np.linalg.norm(q - p))
    count = max(2, int(round(length / panel)))
    for s in (-1, 1):
        o = side * s * w / 2
        if chords:
            beam(m, p + o, q + o, k, t * 1.3)
            beam(m, p + o + up * h, q + o + up * h, k, t * 1.3)
        for i in range(count + 1):
            a = p + (q - p) * i / count + o
            beam(m, a, a + up * h, k, t)
            if i < count:
                b = p + (q - p) * (i + 1) / count + o
                beam(m, a + up * (h if i % 2 else 0), b + up * (0 if i % 2 else h), k, t)
    for i in range(count + 1):
        a = p + (q - p) * i / count
        beam(m, a - side * w / 2, a + side * w / 2, k, t)


def bin_and_chute(m, x, z, y_top, k, rng=None):
    """A loading bin hung under the tipple floor at (x, z), 3 m square tapering to 1 m at 1.5 m down,
    and its chute running 2 m on to a lip 2 m lower, over the track at z."""
    y_bot = y_top - 1.5
    top = [(x - 1.5, z - 1.5), (x + 1.5, z - 1.5), (x + 1.5, z + 1.5), (x - 1.5, z + 1.5)]
    bot = [(x - 0.5, z - 0.5), (x + 0.5, z - 0.5), (x + 0.5, z + 0.5), (x - 0.5, z + 0.5)]
    for i in range(4):
        j = (i + 1) % 4
        mid = ((top[i][0] + top[j][0]) / 2 - x, -0.6, (top[i][1] + top[j][1]) / 2 - z)
        poly(m, [(top[i][0], y_top, top[i][1]), (top[j][0], y_top, top[j][1]),
                 (bot[j][0], y_bot, bot[j][1]), (bot[i][0], y_bot, bot[i][1])], k, mid)
    poly(m, [(px, y_bot, pz) for px, pz in bot], k, -UP)
    oriented_box(m, (x, y_bot + 0.1, z), (x + 2.0, y_bot - 1.9, z), 0.9, 0.45, k, top=False)
    box(m, x - 0.6, x + 0.6, y_bot - 0.35, y_bot, z - 0.6, z + 0.6, ST, bottom=True)


def tipple():
    """A rust-red tin tipple 44 m long and 14 m wide over three loading tracks along X (z = -4.65, 0 and
    4.65), its floor 9 m up on timber bents, its eaves at 18 m, the main ridge at 20.6 m and its
    monitor's at 22 m; a bin and a chute over each track at four places, coal-dusted. The covered
    conveyor gallery runs 70 m down from its -Z side to the headframe's bin house on five battered
    bents; an open slate conveyor climbs 41 m from its +X end to a dump tower toward the spoil heap.
    The bents' ties clear the tracks 6.4 m up, the chutes' lips 5.6 m."""
    rng = seeded("tipple")
    md = Model()
    n = md.near
    TR, TD, TN, CO = M["tin_red"], M["tin_dust"], M["tin"], M["concrete"]
    X0, X1, Y, hz, E, R = -22.0, 22.0, 9.0, 7.0, 18.0, 20.6
    pz, px = (-7.0, -2.3, 2.3, 7.0), (-24.0, -16.0, -8.0, 0.0, 8.0, 16.0, 24.0)
    for x in px:
        for z in pz:
            beam(n, (x, 0.4, z), (x, Y, z), TM, 0.45)
            box(n, x - 0.5, x + 0.5, 0, 0.45, z - 0.5, z + 0.5, CO)
        for a, b in zip(pz, pz[1:]):
            bent(n, (x, a), (x, b), 6.4, Y, TM, t=0.3, ties=1, posts=False)
    for z in pz:
        for a, b in zip(px, px[1:]):
            bent(n, (a, z), (b, z), 0.45, Y, TM, t=0.28, ties=2, posts=False)
    # The floor, the house on it (coal-dusted to the window sills), its roof and the monitor on the ridge.
    box(n, X0 - 2.0, X1 + 2.0, Y, Y + 0.3, -hz - 1.0, hz + 1.0, TM, bottom=True)
    box(n, X0, X1, Y + 0.3, 12.0, -hz, hz, TD, top=False)
    box(n, X0, X1, 12.0, E, -hz, hz, TR, top=False)
    ridge_roof(n, X0, X1, hz, E, R, TN, over=0.5, ends=TR)
    box(n, -14.0, 14.0, R - 0.9, 21.4, -1.8, 1.8, TR, top=False)
    ridge_roof(n, -14.0, 14.0, 1.8, 21.4, 22.0, TN, over=0.3, ends=TR)
    for x in np.arange(-12.0, 13.0, 4.0):
        for s in (-1, 1):
            window(n, (x, 20.7, s * 1.8), (0, 0, s), 1.8, 0.8, ST, GL, panes=(3, 1))
    for x in np.arange(X0 + 3.0, X1 - 1.0, 4.0):
        for s in (-1, 1):
            if s < 0 and abs(x + 8.0) < 2.5:
                continue
            window(n, (x, 14.8, s * hz), (0, 0, s), 1.6, 1.3, ST, GL, panes=(3, 2))
    for x, s in ((X0, -1), (X1, 1)):
        for z in (-4.0, 4.0):
            window(n, (x, 14.8, z), (s, 0, 0), 1.6, 1.3, ST, GL, panes=(3, 2))
        window(n, (x, 18.4, 0), (s, 0, 0), 1.2, 0.9, ST, GL, panes=(2, 1))
        door(n, (x, Y + 0.3, -1.0 if s > 0 else 0.0), (s, 0, 0), 3.0, 3.2, M["oxide"], ST)
    for x in (X0, X1):
        for z in (-hz, hz):
            beam(n, (x, Y + 0.3, z), (x, E, z), ST, 0.16)
    for s in (-1, 1):
        railing(n, (X0 - 1.9, Y + 0.3, s * (hz + 0.9)), (X1 + 1.9, Y + 0.3, s * (hz + 0.9)), 1.0, TM, gap=2.6, t=0.08)
    # A stair up a bent line to the floor: two flights and a landing.
    beam(n, (X1 + 1.0, 0.3, hz + 2.2), (X1 - 8.0, 4.8, hz + 2.2), TM, 0.25)
    beam(n, (X1 - 8.0, 4.8, hz + 1.6), (X1 + 1.0, Y, hz + 1.6), TM, 0.25)
    box(n, X1 - 9.2, X1 - 7.6, 4.6, 4.8, hz + 1.2, hz + 2.6, TM, bottom=True)
    for i in range(8):
        f = (i + 0.5) / 8
        box(n, X1 + 1.0 - 9.0 * f - 0.15, X1 + 1.0 - 9.0 * f + 0.15, 0.3 + 4.5 * f - 0.04, 0.3 + 4.5 * f, hz + 1.95, hz + 2.45, TM)
        box(n, X1 - 8.0 + 9.0 * f - 0.15, X1 - 8.0 + 9.0 * f + 0.15, 4.8 + 4.2 * f - 0.04, 4.8 + 4.2 * f, hz + 1.35, hz + 1.85, TM)
    for zt in TRACKS:
        for x in (-12.0, -4.0, 4.0, 12.0):
            bin_and_chute(n, x, zt, Y, TD)
    # The gallery: a tin box on a truss, its window band, five battered bents under it.
    GX = -8.0
    gp, gq = V((GX, 14.5, -hz)), V((GX, 2.5, -76.5))
    d, side, up = frame_along(gp, gq)
    oriented_box(n, gp, gq, 3.0, 2.8, TR)
    ridge = Mesh()
    oriented_box(ridge, gp + up * 2.8, gq + up * 2.8, 3.3, 0.25, TN)
    put(n, ridge)
    for s in (-1, 1):
        o = side * s * 1.52
        poly(n, [gp + o + up * 1.5, gq + o + up * 1.5, gq + o + up * 2.1, gp + o + up * 2.1], GL, side * s)
    truss_run(n, gp - up * 0.1, gq - up * 0.1, 3.3, 3.0, ST, panel=5.0, t=0.14)

    def under(z):
        return float(gp[1] + (gq[1] - gp[1]) * (gp[2] - z) / (gp[2] - gq[2])) - 0.15
    for z in (-17.0, -28.0, -39.0, -50.0, -61.0):
        tower_bent(n, (GX, z), (1, 0, 0), under(z), 1.7, TM, t=0.34)
    # The slate conveyor: an open truss with its belt, up from the +X end to the dump tower and its bin.
    sp, sq = V((X1 - 0.5, 12.0, -3.0)), V((56.0, 25.0, -22.0))
    sd, sside, sup = frame_along(sp, sq)
    sh = V((sd[0], 0.0, sd[2])) / np.linalg.norm((sd[0], sd[2]))
    truss_run(n, sp, sq, 1.6, 1.5, ST, panel=3.4, t=0.1)
    poly(n, [sp - sside * 0.6 + sup * 0.15, sq - sside * 0.6 + sup * 0.15, sq + sside * 0.6 + sup * 0.15,
             sp + sside * 0.6 + sup * 0.15], BK, sup)
    mid = (sp + sq) / 2
    tower_bent(n, (mid[0], mid[2]), sside, float(mid[1]) - 0.1, 1.0, TM, t=0.3)
    for o in (-2.0, 2.0):
        c = sq + sh * o
        tower_bent(n, (c[0], c[2]), sside, float(sq[1]) - 0.3, 2.0, TM, t=0.36, batter=0.04)
    tb = Mesh()
    box(tb, -2.4, 2.4, 0, 3.4, -2.4, 2.4, TD, top=False, bottom=True)
    gable_roof(tb, 2.4, 3.4, 4.6, -2.4, 2.4, TN, over=0.3)
    for s in (-1, 1):
        poly(tb, [(-2.4, 3.4, s * 2.4), (2.4, 3.4, s * 2.4), (0, 4.6, s * 2.4)], TD, (0, 0, s))
    oriented_box(tb, (0, 0.6, 2.4), (0, -4.5, 9.0), 1.2, 0.6, TD, top=False)
    put(n, tb, np.column_stack((sside, UP, sh)), sq - UP * 0.3)

    # Far: the house, its roof and monitor, the bent lines and floor, the bins, the gallery and its bents
    # as posts, the conveyor and its tower.
    f = md.far
    box(f, X0, X1, Y, E, -hz, hz, TR, top=False)
    ridge_roof(f, X0, X1, hz, E, R, TN, over=0.0, ends=TR)
    box(f, -14.0, 14.0, R - 0.6, 21.8, -1.8, 1.8, TR)
    box(f, X0 - 2.0, X1 + 2.0, Y - 0.3, Y, -hz - 1.0, hz + 1.0, TM, top=False, bottom=True)
    for z in (pz[0], pz[-1]):
        for x in px:
            beam(f, (x, 0, z), (x, Y - 0.3, z), TM, 0.6)
    for zt in TRACKS:
        box(f, -13.5, 13.5, Y - 1.5, Y - 0.3, zt - 1.0, zt + 1.0, TD, top=False, bottom=True)
    oriented_box(f, gp, gq, 3.0, 3.05, TR)
    for z in (-17.0, -28.0, -39.0, -50.0, -61.0):
        for s in (-1, 1):
            beam(f, (GX + s * (1.7 + 0.06 * under(z)), 0, z), (GX + s * 1.7, under(z), z), TM, 0.5)
    oriented_box(f, sp, sq, 1.6, 1.5, ST)
    c = sq - UP * 0.3
    for o in (-2.0, 2.0):
        for s in (-1, 1):
            e = c + sh * o + sside * s * 2.0
            beam(f, (e[0], 0, e[2]), e, TM, 0.5)
    tf = Mesh()
    box(tf, -2.4, 2.4, 0, 4.6, -2.4, 2.4, TD, bottom=True)
    put(f, tf, np.column_stack((sside, UP, sh)), c)
    md.cols += [col_box(px[0] - 0.5, px[-1] + 0.5, 0, Y, z - 0.5, z + 0.5) for z in pz]
    md.cols += [col_box(X0 - 2.0, X1 + 2.0, Y, R, -hz - 1.0, hz + 1.0), col_box(-14.0, 14.0, R, 22.0, -1.8, 1.8),
                col_oriented(gp, gq, 3.4, 3.1), col_oriented(sp, sq, 1.8, 1.7)]
    for z in (-17.0, -28.0, -39.0, -50.0, -61.0):
        h = under(z)
        md.cols.append(col_box(GX - 1.8 - 0.06 * h, GX + 1.8 + 0.06 * h, 0, h, z - 0.3, z + 0.3))
    tw = Mesh()
    box(tw, -2.6, 2.6, -float(sq[1]), 4.6, -4.5, 4.5, 0, bottom=True)
    md.cols.append(put(Mesh(), tw, np.column_stack((sside, UP, sh)), c))

    # The wreck: the bents broken off, the house down across the tracks in sheets and heaps with one
    # gable corner standing, the bins thrown down, the gallery's upper half fallen to the ground at the
    # house and its lower half still on its bents, the conveyor fallen beside its burnt tower.
    W = md.wreck
    scorch(W, (X0 - 3.0, X1 + 3.0, -hz - 3.0, hz + 3.0), s=1.05)
    for x in px:
        for z in pz:
            top = rng.uniform(0.8, 5.5)
            lean = rng.uniform(-0.6, 0.6)
            beam(W, (x, 0.4, z), (x + lean, top, z + lean * 0.5), CH if rng.uniform() < 0.5 else TM, 0.45)
            box(W, x - 0.5, x + 0.5, 0, 0.45, z - 0.5, z + 0.5, CO)
    for i in range(6):
        x = X0 + 4.0 + 7.2 * i
        slab(W, TM, 7.0, 5.0, rot(rng.uniform(-12, 12), rng.uniform(-8, 8), rng.uniform(-14, 14)),
             (x, rng.uniform(0.9, 2.2), rng.uniform(-4.0, 4.0)))
        slab(W, TR if i % 2 else TD, 7.5, 5.5, rot(rng.uniform(-35, 35), rng.uniform(-15, 15), rng.uniform(-25, 25)),
             (x + rng.uniform(-2, 2), rng.uniform(1.6, 3.4), rng.uniform(-6.0, 6.0)))
        heap(W, M["coal"] if i % 2 else CH, x, rng.uniform(-3.0, 3.0), 3.4, 2.2, rng)
    for z in (-hz, hz):
        beam(W, (X1, 0.4, z), (X1, 12.5 if z < 0 else 10.0, z), TM, 0.45)
    wall_run(W, (X1, 3.5, -hz), (X1, 3.5, 2.0), (1, 0, 0), [8.5, 9.0, 6.5, 3.0], TR, rng, t=0.1, burnt=0.35)
    slab(W, TN, 9.0, 7.5, rot(62, 0, 6), (X1 - 3.0, 4.0, hz + 2.0))
    for i, zt in enumerate(TRACKS):
        b = Mesh()
        bin_and_chute(b, 0.0, 0.0, 1.5, TD)
        put(W, lay(b, rot(rng.uniform(40, 120), rng.uniform(0, 360), rng.uniform(-30, 30)), (-10.0 + 10.0 * i, 0, zt + 1.0)))
    cut = -38.5
    gm = V((GX, under(cut) + 0.15, cut))
    gw = Mesh()
    oriented_box(gw, (GX, 0.3, -hz - 2.0), (GX + 1.5, float(gm[1]) - 0.4, cut + 0.5), 3.0, 2.8, TR)
    truss_run(gw, (GX, 0.2, -hz - 2.0), (GX + 1.5, float(gm[1]) - 0.5, cut + 0.5), 3.3, 3.0, ST, panel=5.0, t=0.14)
    put(W, charred(gw, rng, 0.4))
    lower = Mesh()
    oriented_box(lower, gm, gq, 3.0, 2.8, TR)
    truss_run(lower, gm - up * 0.1, gq - up * 0.1, 3.3, 3.0, ST, panel=5.0, t=0.14)
    put(W, charred(lower, rng, 0.3))
    for z in (-17.0, -28.0):
        for s in (-1, 1):
            beam(W, (GX + s * 2.4, 0.4, z), (GX + s * 2.2, rng.uniform(1.0, 3.5), z), CH, 0.34)
    for z in (-39.0, -50.0, -61.0):
        tower_bent(W, (GX, z), (1, 0, 0), under(z), 1.7, TM, t=0.34)
    sw = Mesh()
    truss_run(sw, (0, 0.2, 0), (float(np.linalg.norm(sq - sp)) * 0.8, 0.3, 0), 1.6, 1.5, ST, panel=3.4, t=0.1)
    put(W, charred(sw, rng, 0.4), rot(0, 30, 2), (X1 + 2.5, 0.0, 1.0))
    for o in (-2.0, 2.0):
        cc = sq + sh * o
        stub = rng.uniform(9.0, 14.0)
        tower_bent(W, (cc[0], cc[2]), sside, stub, 2.0 + 0.04 * (float(sq[1]) - 0.3 - stub), CH, t=0.36, batter=0.04)
    md.debris += scatter(rng, (X0, X1, -hz, hz), [TR, TM, CH, TD], 14, big=1.5)
    F = md.wreck_far
    scorch(F, (X0 - 3.0, X1 + 3.0, -hz - 3.0, hz + 3.0), s=1.05, n=8)
    box(F, X0, X1, 0, 3.2, -hz, hz, CH)
    oriented_box(F, (GX, 0.3, -hz - 2.0), (GX + 1.5, float(gm[1]) - 0.4, cut + 0.5), 3.0, 2.8, TR)
    oriented_box(F, gm, gq, 3.0, 2.8, TR)
    for z in (-39.0, -50.0, -61.0):
        box(F, GX - 2.2, GX + 2.2, 0, under(z), z - 0.3, z + 0.3, TM, top=False)
    for o in (-2.0, 2.0):
        cc = sq + sh * o
        box(F, cc[0] - 2.2, cc[0] + 2.2, 0, 11.0, cc[2] - 0.3, cc[2] + 0.3, CH, top=False)
    md.wreck_cols += [col_box(X0, X1, 0, 3.2, -hz, hz),
                      col_oriented((GX, 0.3, -hz - 2.0), (GX + 1.5, float(gm[1]) - 0.4, cut + 0.5), 3.4, 3.1),
                      col_oriented(gm, gq, 3.4, 3.1)]
    for z in (-39.0, -50.0, -61.0):
        h = under(z)
        md.wreck_cols.append(col_box(GX - 1.8 - 0.06 * h, GX + 1.8 + 0.06 * h, 0, h, z - 0.3, z + 0.3))
    return md


def headframe():
    """The steel headframe over the shaft: four battered legs braced in five panels to a sheave deck
    26 m up, two 4 m sheaves on it (30 m to their tops), two back-stays leaning to the hoist house;
    the brick hoist house 14 m by 12 m behind it (-Z), the ropes running from its drums over the
    sheaves and down the shaft to a cage; the tin bin house at the frame's foot (+Z) that takes the
    cage's coal and feeds the gallery."""
    rng = seeded("headframe")
    md = Model()
    n = md.near
    TR, TD, CO, BRK = M["tin_red"], M["tin_dust"], M["concrete"], M["brick"]
    top, b0, b1 = 26.0, 3.2, 1.4

    def half(y):
        return b0 + (b1 - b0) * (y - 0.8) / (top - 0.8)
    hf = Mesh()
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for sx, sz in corners:
        beam(hf, (sx * b0, 0.8, sz * b0), (sx * b1, top, sz * b1), ST, 0.5)
    levels = (0.8, 5.8, 10.8, 15.8, 20.8, top)
    for i, y in enumerate(levels):
        h = half(y)
        for j in range(4):
            (ax, az), (bx, bz) = corners[j], corners[(j + 1) % 4]
            if y > 1.0:
                beam(hf, (ax * h, y, az * h), (bx * h, y, bz * h), ST, 0.26)
            if i:
                hp = half(levels[i - 1])
                lo, hi = ((ax, az), (bx, bz)) if (i + j) % 2 else ((bx, bz), (ax, az))
                beam(hf, (lo[0] * hp, levels[i - 1], lo[1] * hp), (hi[0] * h, y, hi[1] * h), ST, 0.18)
    box(hf, -2.1, 2.1, top, top + 0.4, -2.4, 2.4, ST, bottom=True)
    railing(hf, (-2.0, top + 0.4, -2.3), (-2.0, top + 0.4, 2.3), 1.0, ST, gap=1.2, t=0.06)
    railing(hf, (2.0, top + 0.4, -2.3), (2.0, top + 0.4, 2.3), 1.0, ST, gap=1.2, t=0.06)
    for x in (-0.95, 0.95):
        sh = Mesh()
        spoked(sh, (0, 0, 0), 2.0, ST, n=18, spokes=8, t=0.16)
        put(hf, sh, rot(ry=90), (x, 28.0, -1.0))
        for z in (-1.6, -0.4):
            beam(hf, (x, top + 0.4, z), (x, 28.0, -1.0), ST, 0.18)
    for sx in (-1, 1):
        beam(hf, (sx * b1, top, -b1), (sx * 3.0, 0.8, -18.0), ST, 0.6)
        for f in (0.3, 0.6):
            a = V((sx * b1, top, -b1)) + (V((sx * 3.0, 0.8, -18.0)) - V((sx * b1, top, -b1))) * f
            y = float(a[1])
            beam(hf, a, (sx * half(y), y, -half(y)), ST, 0.24)
    for f in (0.3, 0.6, 0.85):
        a = V((-b1, top, -b1)) + (V((-3.0, 0.8, -18.0)) - V((-b1, top, -b1))) * f
        beam(hf, a, (-a[0], a[1], a[2]), ST, 0.24)
    put(n, hf)
    # The shaft collar and the back-stays' footings, which stay when the frame falls.
    collar = Mesh()
    box(collar, -3.8, 3.8, 0, 0.8, -3.8, 3.8, CO)
    for sx in (-1, 1):
        box(collar, sx * 3.0 - 0.7, sx * 3.0 + 0.7, 0, 0.8, -18.7, -17.3, CO)
    put(n, collar)
    # The ropes: from each drum over its sheave, and down the shaft to the cages.
    for x in (-0.95, 0.95):
        beam(n, (x, 6.2, -22.0), (x, 29.7, -1.6), BK, 0.06)
        beam(n, (x, 28.0, 1.0), (x, 9.5 if x < 0 else 3.0, 1.0), BK, 0.06)
    for x, y in ((-0.95, 7.0), (0.95, 0.5)):
        box(n, x - 0.6, x + 0.6, y, y + 2.5, 0.3, 1.7, ST, bottom=True)
    oriented_box(n, (0, 9.6, 1.6), (0, 7.0, 5.5), 1.2, 0.6, TD, top=False)
    # The bin house: the gallery's foot runs into its +Z end.
    box(n, -3.0, 3.0, 0, 7.5, 4.0, 11.0, TD, top=False)
    ridge = Mesh()
    gable_roof(ridge, 3.0, 7.5, 9.0, 4.0, 11.0, TR, over=0.3)
    put(n, ridge)
    for z, s in ((4.0, -1), (11.0, 1)):
        poly(n, [(-3.0, 7.5, z), (3.0, 7.5, z), (0, 9.0, z)], TD, (0, 0, s))
    door(n, (3.0, 0, 7.5), (1, 0, 0), 2.4, 2.8, M["oxide"], ST)
    # The hoist house: brick, a gable toward the frame with the rope holes, tall windows down its sides.
    hz0, hz1, hw, E, Rg = -34.0, -22.0, 7.0, 9.0, 12.5
    prism(n, [(-hw, 0), (hw, 0), (hw, E), (0, Rg), (-hw, E)], hz0, hz1, BRK, None)
    gable_roof(n, hw, E, Rg, hz0, hz1, TR, over=0.4)
    for s in (-1, 1):
        for z in (-31.0, -28.0, -25.0):
            window(n, (s * hw, 4.6, z), (s, 0, 0), 1.5, 3.0, M["trim_white"], GL, panes=(2, 4))
        K.face_on(n, (s * 0.95, 6.2, hz1), (0, 0, 1), -0.5, 0.5, -0.5, 0.5, BK)
    window(n, (0, 8.8, hz1), (0, 0, 1), 2.0, 1.6, M["trim_white"], GL, panes=(3, 2))
    window(n, (0, 8.8, hz0), (0, 0, -1), 2.0, 1.6, M["trim_white"], GL, panes=(3, 2))
    door(n, (-3.5, 0, hz1), (0, 0, 1), 2.0, 3.0, M["oxide"], M["trim_white"])
    box(n, -1.2, 1.2, Rg - 0.6, Rg + 1.0, -30.5, -25.5, TR, top=False)
    vr = Mesh()
    gable_roof(vr, 1.2, Rg + 1.0, Rg + 1.5, -30.5, -25.5, TR, over=0.25)
    put(n, vr)
    # Far: the frame as its four legs, girts and back-stays, the deck and sheaves, the houses as blocks.
    f = md.far
    for sx, sz in corners:
        beam(f, (sx * b0, 0, sz * b0), (sx * b1, top, sz * b1), ST, 0.7)
    for y in (10.8, 20.8):
        h = half(y)
        for j in range(4):
            (ax, az), (bx, bz) = corners[j], corners[(j + 1) % 4]
            beam(f, (ax * h, y, az * h), (bx * h, y, bz * h), ST, 0.4)
    for sx in (-1, 1):
        beam(f, (sx * b1, top, -b1), (sx * 3.0, 0, -18.0), ST, 0.8)
    box(f, -2.1, 2.1, top, top + 0.4, -2.4, 2.4, ST, bottom=True)
    for x in (-0.95, 0.95):
        sh = Mesh()
        cylinder(sh, 0, 0, 2.0, -0.12, 0.12, 8, ST, top=ST, bottom=ST)
        put(f, sh, rot(rz=90), (x, 28.0, -1.0))
    prism(f, [(-hw, 0), (hw, 0), (hw, E), (0, Rg), (-hw, E)], hz0, hz1, BRK, TR)
    box(f, -3.0, 3.0, 0, 9.0, 4.0, 11.0, TD)
    md.cols += [col_frustum(b0 + 0.3, b1 + 0.4, 0, top + 0.4), col_box(-2.2, 2.2, top, 30.2, -3.2, 1.2),
                col_oriented((0, top - 0.5, -b1), (0, 0.8, -18.0), 6.8, 0.8),
                col_prism([(-hw, 0), (hw, 0), (hw, E), (0, Rg), (-hw, E)], hz0, hz1), col_box(-3.0, 3.0, 0, 9.0, 4.0, 11.0)]
    # The wreck: the frame down on its side across the bin house's ground, a back-stay standing to a
    # stump, the other fallen; the hoist house burnt to broken walls; the bin house down in sheets.
    W = md.wreck
    fallen = lay(charred(hf, rng, 0.3), rot(rz=-84, ry=12), (2.0, 0, 0.0), sink=0.1)
    put(W, fallen)
    put(W, collar)
    beam(W, (3.0, 0.8, -18.0), (2.6, 9.5, -14.0), CH, 0.6)
    burnt = Model()
    burnt_masonry(burnt, (-hw, hw, hz0, hz1), E, BRK, TR, rng, far_h=4.0)
    put(W, burnt.wreck)
    md.debris += burnt.debris
    heap(W, CH, 0.0, 7.5, 3.4, 1.8, rng)
    for i in range(3):
        slab(W, TD if i % 2 else TR, 5.0, 3.6, rot(rng.uniform(-30, 30), rng.uniform(0, 90), rng.uniform(-20, 20)),
             (rng.uniform(-3, 3), 0.9 + i * 0.4, 7.5 + rng.uniform(-2, 2)))
    md.debris += scatter(rng, (-4, 4, -4, 11), [ST, TD, CH], 8, big=1.2)
    F = md.wreck_far
    scorch(F, (-4.0, 4.0, -4.0, 11.0), n=8)
    put(F, burnt.wreck_far)
    lo, hi = bounds(fallen)
    box(F, lo[0], hi[0], 0, min(hi[1], 4.5), -2.5, 4.5, ST, top=True)
    md.wreck_cols += [col_box(lo[0], hi[0], 0, min(hi[1], 4.5), -2.5, 4.5), col_box(-3.0, 3.0, 0, 1.8, 4.0, 11.0)]
    md.wreck_cols += burnt.wreck_cols
    return md


def powerhouse():
    """The brick boiler house 18 m by 14 m under a tin roof with a monitor, its coal bunker, and the
    brick stack beside it on a square base 6.4 m across and 5 m high: the round shaft tapers from 5.2 m
    to 3.2 m across up to 41 m, iron-banded, under a corbelled cap whose mouth (STACK_TOP) is 42 m up."""
    rng = seeded("powerhouse")
    md = Model()
    n = md.near
    TR, CO, BRK, CL = M["tin_red"], M["concrete"], M["brick"], M["coal"]
    hx, hz, E, R = 9.0, 7.0, 8.0, 11.0
    sx, mouth, sz = STACK_TOP
    box(n, -hx, hx, 0, E, -hz, hz, BRK, top=False)
    ridge_roof(n, -hx, hx, hz, E, R, TR, over=0.4, ends=BRK)
    box(n, -6.0, 6.0, R - 0.8, R + 0.8, -1.4, 1.4, TR, top=False)
    ridge_roof(n, -6.0, 6.0, 1.4, R + 0.8, R + 1.3, TR, over=0.25, ends=TR)
    for s in (-1, 1):
        for x in (-6.0, -2.0, 2.0, 6.0):
            window(n, (x, 4.0, s * hz), (0, 0, s), 1.6, 3.2, M["trim_white"], GL, panes=(2, 4))
        for x in (-4.0, 0.0, 4.0):
            window(n, (x, R + 0.1, s * 1.4), (0, 0, s), 1.8, 0.8, ST, GL, panes=(3, 1))
    door(n, (-hx, 0, 0), (-1, 0, 0), 3.4, 4.2, M["oxide"], M["trim_white"])
    for z in (-4.2, 4.2):
        window(n, (-hx, 4.0, z), (-1, 0, 0), 1.6, 3.2, M["trim_white"], GL, panes=(2, 4))
    window(n, (hx, 4.0, -4.0), (1, 0, 0), 1.6, 3.2, M["trim_white"], GL, panes=(2, 4))
    # The breeching from the boilers to the stack.
    oriented_box(n, (hx - 0.5, 6.4, 0), (sx - 2.0, 6.4, 0), 1.8, 1.8, ST)
    # The stack: base, cornice, the tapering banded shaft, the corbelled cap and its sooted mouth.
    box(n, sx - 3.2, sx + 3.2, 0, 5.0, sz - 3.2, sz + 3.2, BRK)
    box(n, sx - 3.45, sx + 3.45, 5.0, 5.4, sz - 3.45, sz + 3.45, CO, bottom=True)
    r0, r1, y0, y1 = 2.6, 1.6, 5.4, 39.6
    frustum(n, sx, sz, r0, r1, y0, y1, 16, BRK)
    for y in np.arange(9.0, 38.0, 5.0):
        r = r0 + (r1 - r0) * (y - y0) / (y1 - y0)
        frustum(n, sx, sz, r + 0.04, r + 0.035, y, y + 0.14, 16, ST)
    frustum(n, sx, sz, r1, 1.95, y1, 40.6, 16, BRK)
    frustum(n, sx, sz, 1.95, 1.95, 40.6, 41.4, 16, BK)
    frustum(n, sx, sz, 1.95, 1.75, 41.4, mouth, 16, BK, top=BK)
    # The coal bunker by the door and the ash pile at the stack's foot.
    tub(n, -hx - 6.0, -hx - 1.0, 0, 2.4, -6.0, -1.5, TM, t=0.15, floor=1.6, floor_k=CL)
    heap(n, CL, -hx - 3.5, -3.75, 2.0, 3.4, rng, y=1.6)
    heap(n, CH, sx + 1.0, 5.5, 2.6, 1.4, rng)
    f = md.far
    box(f, -hx, hx, 0, E, -hz, hz, BRK, top=False)
    ridge_roof(f, -hx, hx, hz, E, R, TR, over=0.0, ends=BRK)
    box(f, sx - 3.2, sx + 3.2, 0, 5.4, sz - 3.2, sz + 3.2, BRK, top=False)
    frustum(f, sx, sz, r0, 1.9, y0, mouth, 8, BRK, top=BK, phase=22.5)
    md.cols += [col_box(-hx, hx, 0, R + 1.3, -hz, hz), col_box(sx - 3.2, sx + 3.2, 0, 5.4, sz - 3.2, sz + 3.2),
                col_cyl(sx, sz, r0, 5.4, 22.0), col_cyl(sx, sz, 2.1, 22.0, mouth)]
    # The wreck: the house burnt to its broken walls, the stack broken off 11 m up and the shaft lying
    # out to +X in four drums and its cap, brick heaped where they broke.
    W = md.wreck
    burnt_masonry(md, (-hx, hx, -hz, hz), E, BRK, TR, rng, far_h=3.5)
    box(W, sx - 3.2, sx + 3.2, 0, 5.0, sz - 3.2, sz + 3.2, BRK)
    stump = 11.0
    frustum(W, sx, sz, r0, r0 + (r1 - r0) * (stump - y0) / (y1 - y0), y0, stump, 16, BRK,
            tops=[stump - rng.uniform(0, 2.2) for _ in range(16)])
    x, length = sx + 3.5, (y1 - stump) / 4
    for i in range(4):
        ya, yb = stump + i * length, stump + (i + 1) * length - 0.6
        ra = r0 + (r1 - r0) * (ya - y0) / (y1 - y0)
        rb = r0 + (r1 - r0) * (yb - y0) / (y1 - y0)
        drum = Mesh()
        frustum(drum, 0, 0, ra, rb, 0, yb - ya, 12, BRK, top=CH)
        poly(drum, [(ra * math.cos(2 * math.pi * k / 12), 0, ra * math.sin(2 * math.pi * k / 12)) for k in range(12)], CH, -UP)
        put(W, lay(drum, rot(rz=-90, ry=rng.uniform(-6, 6), rx=rng.uniform(0, 40)), (x + ra, 0, sz + rng.uniform(-0.8, 0.8)), sink=0.25))
        heap(W, BRK, x + 0.3, sz + rng.uniform(-1, 1), ra * 1.1, 1.0, rng)
        x += (yb - ya) + 1.4
    cap = Mesh()
    frustum(cap, 0, 0, 1.95, 1.75, 0, 1.8, 12, BK, top=BK)
    put(W, lay(cap, rot(rz=-80, ry=20), (x + 1.5, 0, sz + 1.2), sink=0.2))
    F = md.wreck_far
    box(F, sx - 3.2, sx + 3.2, 0, 5.0, sz - 3.2, sz + 3.2, BRK)
    frustum(F, sx, sz, r0, 2.3, y0, stump, 8, BRK, phase=22.5)
    box(F, sx + 3.5, x, 0, 3.6, sz - 1.8, sz + 1.8, BRK)
    md.wreck_cols += [col_box(sx - 3.2, sx + 3.2, 0, 5.0, sz - 3.2, sz + 3.2), col_cyl(sx, sz, r0, 5.0, stump),
                      col_box(sx + 3.5, x, 0, 3.6, sz - 1.8, sz + 1.8)]
    return md


# ---- rolling stock: wheels on y = 0 (the rail top), the length along X

# The locomotive's crank pins: their radius on the drivers and each side's angle at rest, the -Z side first (quartered).
# Train.cs holds the same to drive the rods.
LOCO_CRANK_R, LOCO_CRANKS = 0.32, (math.pi / 2, 0.0)

def truck(m, x, r=0.42, k=TI):
    """A freight truck centred at x: four wheels on two axles 1.7 m apart, treads 1.5 m apart; each
    side an arch-bar frame with its journal boxes and spring nest, the bolster and the brake beams."""
    for dx in (-0.85, 0.85):
        for z in (-0.75, 0.75):
            wheel(m, (x + dx, r, z), r, 0.14, k, n=16)
            wheel(m, (x + dx, r, z * 1.02), r * 0.42, 0.18, k, n=8)
        beam(m, (x + dx, r, -0.86), (x + dx, r, 0.86), k, 0.13)
        beam(m, (x + dx * 0.55, r - 0.04, -0.82), (x + dx * 0.55, r - 0.04, 0.82), k, 0.1)
    for z in (-0.95, 0.95):
        prism(m, [(x - 1.2, 0.36), (x + 1.2, 0.36), (x + 1.2, 0.56), (x + 0.5, 0.84), (x - 0.5, 0.84), (x - 1.2, 0.56)],
              z - 0.06, z + 0.06, k, k, bottom=True)
        for dx in (-0.85, 0.85):
            box(m, x + dx - 0.18, x + dx + 0.18, r - 0.14, r + 0.16, z - 0.11, z + 0.11, k, bottom=True)
        for dz in (-0.12, 0.12):
            cylinder(m, x + dz * 1.4, z, 0.08, 0.52, 0.74, 6, ST, top=ST)
    box(m, x - 0.22, x + 0.22, 0.74, 0.98, -1.05, 1.05, k, bottom=True)


def truck_lo(m, x, k=CH):
    """A wreck's truck: four wheels and two side frames."""
    for dx in (-0.85, 0.85):
        for z in (-0.75, 0.75):
            wheel(m, (x + dx, 0.42, z), 0.42, 0.14, k, n=10)
    for z in (-0.95, 0.95):
        box(m, x - 1.2, x + 1.2, 0.36, 0.8, z - 0.06, z + 0.06, k)


def coupler(m, x, s, y=0.88, k=TI):
    """A knuckle coupler on the end at x (s = 1 the +X end): the shank in its draft gear, the head and
    knuckle, the cut lever across the end, the air hose."""
    a, b = sorted((x, x + s * 0.62))
    box(m, a, b, y - 0.11, y + 0.11, -0.12, 0.12, k, bottom=True)
    a, b = sorted((x + s * 0.62, x + s * 0.92))
    box(m, a, b, y - 0.2, y + 0.2, -0.26, 0.12, k, bottom=True)
    a, b = sorted((x + s * 0.8, x + s * 1.0))
    box(m, a, b, y - 0.17, y + 0.17, 0.12, 0.3, k, bottom=True)
    beam(m, (x + s * 0.06, y + 0.42, -1.25), (x + s * 0.06, y + 0.42, -0.05), k, 0.04)
    beam(m, (x + s * 0.05, y - 0.18, 0.4), (x + s * 0.55, y - 0.5, 0.42), BK, 0.07)


def brake_wheel(m, at, k=TI, r=0.4):
    """A hand-brake wheel on its staff, the wheel facing along X at at."""
    w = Mesh()
    spoked(w, (0, 0, 0), r, k, n=12, spokes=4, t=0.05)
    put(m, w, rot(ry=90), at)
    beam(m, (at[0], 1.0, at[2]), at, k, 0.05)


def brake_gear(m, y, k=TI):
    """The air brake under a car's floor at y: the reservoir and cylinder on the sill, the levers and the rod to the trucks."""
    drum_x(m, -1.6, -0.2, y - 0.42, 0.62, 0.26, k, n=10)
    drum_x(m, 0.2, 0.75, y - 0.38, 0.55, 0.2, k, n=10)
    beam(m, (0.75, y - 0.38, 0.55), (2.2, y - 0.4, 0.1), k, 0.05)
    beam(m, (-0.2, y - 0.4, 0.4), (-2.6, y - 0.45, 0.1), k, 0.05)
    beam(m, (2.2, y - 0.25, -0.45), (2.2, y - 0.6, 0.45), k, 0.06)
    beam(m, (-2.6, y - 0.25, -0.45), (-2.6, y - 0.6, 0.45), k, 0.06)


def grab(m, a, b, k=TI):
    beam(m, a, b, k, 0.035)


def car_end_gear(m, L, y0, hw, k=TI, brake=True):
    """Both ends' couplers and end sills, the brake wheel high on the +X end, grab irons at the corners."""
    for s in (-1, 1):
        coupler(m, s * L, s, k=k)
        a, b = sorted((s * L, s * (L + 0.14)))
        box(m, a, b, y0 - 0.38, y0 + 0.02, -hw + 0.05, hw - 0.05, k, bottom=True)
        for z in (-hw + 0.25, hw - 0.25):
            grab(m, (s * (L + 0.08), y0 + 0.35, z - 0.2), (s * (L + 0.08), y0 + 0.35, z + 0.2), k)
    if brake:
        brake_wheel(m, (L + 0.22, y0 + 2.1, -0.75), k)


def car_wreck(md, L, hw, y0, y1, k, rng, roof=None, spill=None, trucks=(-3.6, 3.6), ribs=0, lean=14.0):
    """A burnt car off its trucks: the body sagged in the middle (two halves each dipped toward the
    break), slewed off the track and leaning, its roof (when given, a function drawing it in the car's
    frame) fallen in; one truck left under an end and the other torn off beside it; coal spilled."""
    body = Mesh()
    drop = y0 - 0.55
    for s in (-1, 1):
        h = Mesh()
        x0, x1 = sorted((0.05 * s, s * L))
        tub(h, x0, x1, y0 - drop, y1 - drop - rng.uniform(0.0, 0.5), -hw, hw, k, t=0.07, floor=y0 - drop + 0.2)
        for i in range(ribs):
            x = s * L * (i + 0.5) / ribs
            for zs in (-1, 1):
                obox(h, (x, y0 - drop, zs * hw), (0, 0, zs), -0.06, 0.06, 0, y1 - y0 - 0.4, 0, 0.08, k)
        if roof is not None:
            roof(h, x0, x1, y1 - drop)
        put(body, charred(h, rng, 0.5), rot(rz=s * 7.0), pivot=(0, y0 - drop, 0))
    w = lay(body, rot(rx=lean, ry=rng.uniform(6, 14)), (0, 0, -1.2), sink=0.15)
    put(md.wreck, w)
    lo, hi = bounds(w)
    scorch(md.wreck, (lo[0], hi[0], lo[2] - 0.8, hi[2] + 0.8), s=1.15)
    truck_lo(md.wreck, trucks[0] + 0.3)
    tw = Mesh()
    truck_lo(tw, 0.0)
    put(md.wreck, lay(tw, rot(rx=rng.uniform(60, 90), ry=rng.uniform(-30, 30)), (trucks[1] + 1.0, 0, hi[2] + 1.6), sink=0.05))
    if spill is not None:
        for x in np.linspace(lo[0] + 2.0, hi[0] - 2.0, 3):
            heap(md.wreck, spill, x + rng.uniform(-0.8, 0.8), lo[2] - 1.2, 1.6, 0.9, rng)
    md.debris += scatter(rng, (lo[0], hi[0], lo[2], hi[2]), [k, CH, TI], 4, big=0.8)
    scorch(md.wreck_far, (lo[0], hi[0], lo[2] - 0.8, hi[2] + 0.8), s=1.15, n=8)
    box(md.wreck_far, lo[0], hi[0], 0, hi[1], lo[2], hi[2], k)
    md.wreck_cols.append(col_box(lo[0], hi[0], 0, hi[1], lo[2], hi[2]))


def stock_far(md, L, y0, y1, hw, k, trucks, top=None):
    f = md.far
    box(f, -L, L, y0, y1, -hw, hw, k, top=top is None)
    if top is not None:
        top(f)
    for x in trucks:
        box(f, x - 1.2, x + 1.2, 0, y0, -0.95, 0.95, TI, top=False)
    md.cols.append(col_box(-L - 0.5, L + 0.5, 0, y1, -hw, hw))


def hopper(name):
    """A 55-ton two-bay steel coal hopper, 10.4 m over the end sills and 3.1 m wide, dark grey-brown
    paint over rust: ten ribs a side under a top chord, the stencilled initials and number, the two
    hopper bays between the trucks with their doors, the slope sheets inside, the brake wheel high on
    the +X end, ladders and grabs, couplers; the loaded one heaped with coal."""
    rng = seeded(name)
    loaded = name == "hopper_loaded"
    md = Model()
    body, gear = Mesh(), [Mesh(), Mesh()]
    L, hw, y0, y1 = 5.2, 1.55, 1.15, 3.55
    box(body, -L, L, y0, y1, -hw, hw, HP, top=False)
    a0, a1, c0, c1 = -L + 0.08, L - 0.08, -hw + 0.08, hw - 0.08
    for (p0, p1, out) in (((a0, c0), (a0, c1), (1, 0, 0)), ((a1, c0), (a1, c1), (-1, 0, 0)),
                          ((a0, c0), (a1, c0), (0, 0, 1)), ((a0, c1), (a1, c1), (0, 0, -1))):
        poly(body, [(p0[0], 1.2, p0[1]), (p1[0], 1.2, p1[1]), (p1[0], y1, p1[1]), (p0[0], y1, p0[1])], HP, out)
    for pts in ([(-L, y1, -hw), (L, y1, -hw), (a1, y1, c0), (a0, y1, c0)], [(L, y1, -hw), (L, y1, hw), (a1, y1, c1), (a1, y1, c0)],
                [(L, y1, hw), (-L, y1, hw), (a0, y1, c1), (a1, y1, c1)], [(-L, y1, hw), (-L, y1, -hw), (a0, y1, c0), (a0, y1, c1)]):
        poly(body, pts, HP, UP)
    # The slope sheets: down from both ends to the bays, a ridge between the bays.
    prof = [(a0, 3.15), (-2.35, 1.45), (-1.25, 1.2), (-0.15, 1.45), (0.0, 1.95), (0.15, 1.45), (1.25, 1.2), (2.35, 1.45), (a1, 3.15)]
    for (xa, ya), (xb, yb) in zip(prof, prof[1:]):
        poly(body, [(xa, ya, c0), (xb, yb, c0), (xb, yb, c1), (xa, ya, c1)], HP, (ya - yb, abs(xb - xa), 0))
    for x in np.linspace(-L + 0.3, L - 0.3, 10):
        for s in (-1, 1):
            obox(body, (x, y0 - 0.05, s * hw), (0, 0, s), -0.07, 0.07, 0, y1 - y0, 0, 0.09, HP)
    for s in (-1, 1):
        obox(body, (0, y1 - 0.16, s * hw), (0, 0, s), -L - 0.05, L + 0.05, 0, 0.16, 0, 0.12, HP)
        obox(body, (0, y0 - 0.05, s * hw), (0, 0, s), -L, L, 0, 0.18, 0, 0.1, HP)
        K.face_on(body, (-2.05, 2.62, s * hw), (0, 0, s), -1.35, 1.35, -0.55, 0.55, M["letters_hopper"], lift=0.012)
    for cx in (-1.25, 1.25):
        a, b = 1.1, 0.35
        top = [(cx - a, y0, -hw + 0.1), (cx + a, y0, -hw + 0.1), (cx + a, y0, hw - 0.1), (cx - a, y0, hw - 0.1)]
        bot = [(cx - b, 0.55, -0.62), (cx + b, 0.55, -0.62), (cx + b, 0.55, 0.62), (cx - b, 0.55, 0.62)]
        for i in range(4):
            j = (i + 1) % 4
            mid = (np.array(top[i]) + top[j] + bot[i] + bot[j]) / 4 - (cx, 0.8, 0)
            poly(body, [top[i], top[j], bot[j], bot[i]], HP, mid)
        for s in (-1, 1):
            door_pts = [(cx + s * 0.02, 0.55, -0.6), (cx + s * 0.4, 0.42, -0.6), (cx + s * 0.4, 0.42, 0.6), (cx + s * 0.02, 0.55, 0.6)]
            poly(body, door_pts, TI, (s * 0.3, -1, 0))
            poly(body, door_pts, TI, (-s * 0.3, 1, 0))
        beam(body, (cx - 0.5, 0.5, -0.75), (cx + 0.5, 0.5, -0.75), TI, 0.06)
        beam(body, (cx, 0.5, -0.75), (cx, 1.05, -1.5), TI, 0.05)
    box(body, -L, L, y0 - 0.32, y0, -0.25, 0.25, TI, bottom=True)
    car_end_gear(body, L, y0, hw)
    brake_gear(body, y0)
    end_ladders(body, L, 0.9, y1, hw, TI)
    side_ladders(body, L, 0.9, y1, hw, TI)
    for s in (-1, 1):
        for x in (-L + 0.35, L - 0.35):
            grab(body, (x, 1.5, s * (hw + 0.1)), (x, 3.2, s * (hw + 0.1)))
    if loaded:
        poly(body, [(a0, y1 - 0.12, c0), (a1, y1 - 0.12, c0), (a1, y1 - 0.12, c1), (a0, y1 - 0.12, c1)], M["coal"], UP)
        for cx in (-3.3, 0.0, 3.3):
            heap(body, M["coal"], cx, 0.0, 1.15, y1 + 0.65, rng, n=8, y=y1 - 0.12)
    truck(gear[0], -3.6)
    truck(gear[1], 3.6)
    md.parts.update(("truck%d" % i, g) for i, g in enumerate(gear))
    put(md.near, body)

    def coal_top(f):
        if loaded:
            ridge = Mesh()
            prism(ridge, [(-hw, y1), (hw, y1), (0.4, y1 + 0.6), (-0.4, y1 + 0.6)], -L + 0.3, L - 0.3, M["coal"], M["coal"])
            put(f, ridge, rot(ry=90))
            poly(f, [(-L, y1, -hw), (L, y1, -hw), (L, y1, hw), (-L, y1, hw)], M["coal"], UP)
        else:
            poly(f, [(-L, y1, -hw), (L, y1, -hw), (L, y1, hw), (-L, y1, hw)], HP, UP)
    stock_far(md, L, y0, y1, hw, HP, (-3.6, 3.6), top=coal_top)
    car_wreck(md, L, hw, y0, y1, HP, rng, spill=M["coal"] if loaded else None, ribs=8)
    return md


def end_ladders(m, L, y0, y1, hw, k):
    for s in (-1, 1):
        for z in (hw - 0.15, hw - 0.6):
            beam(m, (s * (L + 0.06), y0, z), (s * (L + 0.06), y1, z), k, 0.05)
        for y in np.arange(y0 + 0.3, y1, 0.45):
            beam(m, (s * (L + 0.06), y, hw - 0.6), (s * (L + 0.06), y, hw - 0.15), k, 0.04)


def side_ladders(m, L, y0, y1, hw, k):
    for s in (-1, 1):
        x = -s * (L - 0.3)
        for dx in (-0.22, 0.22):
            beam(m, (x + dx, y0, s * (hw + 0.07)), (x + dx, y1, s * (hw + 0.07)), k, 0.045)
        for y in np.arange(y0 + 0.3, y1, 0.45):
            beam(m, (x - 0.22, y, s * (hw + 0.07)), (x + 0.22, y, s * (hw + 0.07)), k, 0.035)


def boxcar():
    """A 40-foot single-sheathed boxcar, 12.2 m over the end sills, weathered boxcar red: board sides
    behind steel posts and diagonal braces, ribbed steel ends, a low roof with its running board and
    the lateral walks at the ends, the sliding door on its top and bottom tracks, ladders, grabs and the
    brake wheel, the stencilled initials and number."""
    rng = seeded("boxcar")
    md = Model()
    body, gear = Mesh(), [Mesh(), Mesh()]
    L, hw, y0, y1 = 6.1, 1.5, 1.15, 4.0
    box(body, -L, L, y0, y1, -hw, hw, BR_CAR, top=False, bottom=True)
    r = Mesh()
    gable_roof(r, hw, y1, y1 + 0.28, -L, L, BR_CAR, over=0.1)
    put(body, r, rot(ry=90))
    for s in (-1, 1):
        poly(body, [(s * L, y1, -hw), (s * L, y1, hw), (s * L, y1 + 0.28, 0)], BR_CAR, (s, 0, 0))
    # The running board on its saddles, the lateral walks at the ends.
    box(body, -L - 0.05, L + 0.05, y1 + 0.36, y1 + 0.42, -0.3, 0.3, TM, bottom=True)
    for x in np.linspace(-L + 0.3, L - 0.3, 9):
        box(body, x - 0.05, x + 0.05, y1 + 0.2, y1 + 0.36, -0.28, 0.28, TI)
    for s in (-1, 1):
        box(body, s * (L - 0.6) - 0.3, s * (L - 0.6) + 0.3, y1 + 0.3, y1 + 0.36, -hw + 0.1, hw - 0.1, TM, bottom=True)
    for s in (-1, 1):
        # The door: its leaf with Z braces, the top and bottom tracks and the hangers.
        obox(body, (0, y0, s * hw), (0, 0, s), -0.95, 0.95, 0.05, y1 - y0 - 0.32, 0, 0.07, BR_CAR)
        for (u0, v0), (u1, v1) in (((-0.85, 0.2), (0.85, 1.3)), ((-0.85, 1.4), (0.85, 2.4))):
            u, _, nn = K.frame_of((0, 0, s))
            beam(body, V((0, y0 + v0, s * hw)) + u * u0 + nn * 0.1, V((0, y0 + v1, s * hw)) + u * u1 + nn * 0.1, BR_CAR, 0.07)
        obox(body, (0, y1 - 0.3, s * hw), (0, 0, s), -2.1, 1.0, 0, 0.12, 0.06, 0.16, TI)
        obox(body, (0, y0 + 0.02, s * hw), (0, 0, s), -2.1, 1.0, 0, 0.1, 0.06, 0.15, TI)
        for u in (-0.7, 0.7):
            obox(body, (0, y1 - 0.42, s * hw), (0, 0, s), u - 0.08, u + 0.08, 0, 0.25, 0.08, 0.17, TI)
        # The posts and diagonal braces of each side's four panels.
        xs = (-L + 0.1, -4.0, -1.95, 1.95, 4.0, L - 0.1)
        for x in xs:
            obox(body, (x, y0, s * hw), (0, 0, s), -0.05, 0.05, 0, y1 - y0, 0, 0.07, TI)
        for xa, xb in ((-L + 0.1, -4.0), (-4.0, -1.95), (1.95, 4.0), (4.0, L - 0.1)):
            lean = 1 if xa < 0 else -1
            ya, yb = (y0 + 0.1, y1 - 0.1) if lean > 0 else (y1 - 0.1, y0 + 0.1)
            beam(body, (xa, ya, s * (hw + 0.035)), (xb, yb, s * (hw + 0.035)), TI, 0.07)
        K.face_on(body, (3.0, 2.95, s * hw), (0, 0, s), -0.95, 0.95, -0.4, 0.4, M["letters_boxcar"], lift=0.012)
        # The steel end: its ribs.
        for y in np.arange(y0 + 0.35, y1 - 0.1, 0.42):
            obox(body, (s * L, y, 0), (s, 0, 0), -hw + 0.1, hw - 0.1, -0.06, 0.06, 0, 0.05, TI)
    box(body, -L, L, y0 - 0.32, y0, -0.25, 0.25, TI, bottom=True)
    car_end_gear(body, L, y0, hw)
    brake_gear(body, y0)
    end_ladders(body, L, 0.9, y1, hw, TI)
    side_ladders(body, L, 0.9, y1, hw, TI)
    truck(gear[0], -4.5)
    truck(gear[1], 4.5)
    md.parts.update(("truck%d" % i, g) for i, g in enumerate(gear))
    put(md.near, body)

    def roof(f):
        r = Mesh()
        gable_roof(r, hw, y1, y1 + 0.28, -L, L, BR_CAR, over=0.0)
        put(f, r, rot(ry=90))
        box(f, -L, L, y1 + 0.3, y1 + 0.42, -0.3, 0.3, TM)
    stock_far(md, L, y0, y1, hw, BR_CAR, (-4.5, 4.5), top=roof)

    def fallen_roof(h, x0, x1, y):
        p = [(x0 + 0.2, y - 1.0, -hw + 0.15), (x1 - 0.2, y - 0.6, -hw + 0.15), (x1 - 0.2, y - 0.3, hw - 0.15), (x0 + 0.2, y - 1.3, hw - 0.15)]
        poly(h, p, BR_CAR, (0, 1, 0))
        poly(h, p, CH, (0, -1, 0))
    car_wreck(md, L, hw, y0, y1, BR_CAR, rng, roof=fallen_roof, trucks=(-4.5, 4.5), ribs=5)
    return md


def caboose():
    """A wooden caboose in boxcar red with a centre cupola glazed all round, end platforms with railings
    and steps, windows down the sides and a stove pipe, 9.2 m over the platforms."""
    rng = seeded("caboose")
    md = Model()
    body, gear = Mesh(), [Mesh(), Mesh()]
    L, P, hw, y0, y1 = 3.6, 4.6, 1.45, 1.2, 3.7
    OX, TR = BR_CAR, M["trim_white"]
    box(body, -L, L, y0, y1, -hw, hw, OX, top=False, bottom=True)
    r = Mesh()
    gable_roof(r, hw, y1, y1 + 0.3, -L - 0.4, L + 0.4, M["tarpaper"], over=0.12)
    put(body, r, rot(ry=90))
    for s in (-1, 1):
        poly(body, [(s * L, y1, -hw), (s * L, y1, hw), (s * L, y1 + 0.3, 0)], OX, (s, 0, 0))
    box(body, -0.85, 0.85, y1 + 0.2, y1 + 1.35, -1.1, 1.1, OX, top=False)
    r = Mesh()
    gable_roof(r, 1.1, y1 + 1.35, y1 + 1.55, -0.85, 0.85, M["tarpaper"], over=0.12)
    put(body, r, rot(ry=90))
    for s in (-1, 1):
        poly(body, [(s * 0.85, y1 + 1.35, -1.1), (s * 0.85, y1 + 1.35, 1.1), (s * 0.85, y1 + 1.55, 0)], OX, (s, 0, 0))
        window(body, (s * 0.85, y1 + 0.8, 0), (s, 0, 0), 1.2, 0.55, TR, GL, panes=(2, 1), proud=0.04)
        window(body, (0, y1 + 0.8, s * 1.1), (0, 0, s), 1.1, 0.55, TR, GL, panes=(2, 1), proud=0.04)
        for x in (-2.4, -1.0, 1.0, 2.4):
            window(body, (x, y0 + 1.5, s * hw), (0, 0, s), 0.6, 0.8, TR, GL, panes=(1, 2), proud=0.04)
        door(body, (s * L, y0, 0), (s, 0, 0), 0.8, 2.1, OX, TR, proud=0.04)
        window(body, (s * L, y0 + 1.5, 0.95), (s, 0, 0), 0.45, 0.7, TR, GL, panes=(1, 1), proud=0.04)
        a, b = sorted((s * L, s * P))
        box(body, a, b, y0 - 0.2, y0, -hw, hw, TM, bottom=True)
        for z in (-hw + 0.06, hw - 0.06):
            railing(body, (s * L, y0, z), (s * (P - 0.06), y0, z), 1.0, TI, gap=0.5, t=0.05)
            beam(body, (s * (P - 0.06), y0, z), (s * (P - 0.06), y1 + 0.1, z), TI, 0.06)
        railing(body, (s * (P - 0.06), y0, -0.6), (s * (P - 0.06), y0, 0.6), 1.0, TI, gap=0.5, t=0.05)
        for z in (-hw + 0.3, hw - 0.3):
            box(body, a + 0.1, b - 0.1, 0.55, 0.62, z - 0.25, z + 0.25, TI)
    cylinder(body, -1.8, 0.6, 0.12, y1, y1 + 1.2, 8, BK, top=BK)
    box(body, -P, P, y0 - 0.5, y0 - 0.2, -0.25, 0.25, TI, bottom=True)
    car_end_gear(body, P, y0 - 0.2, hw, brake=False)
    brake_wheel(body, (P - 0.1, y0 + 1.0, -0.9))
    brake_gear(body, y0 - 0.2)
    truck(gear[0], -2.7)
    truck(gear[1], 2.7)
    md.parts.update(("truck%d" % i, g) for i, g in enumerate(gear))
    put(md.near, body)

    def top(f):
        r = Mesh()
        gable_roof(r, hw, y1, y1 + 0.3, -L, L, M["tarpaper"], over=0.0)
        put(f, r, rot(ry=90))
        box(f, -0.85, 0.85, y1 + 0.2, y1 + 1.5, -1.1, 1.1, OX)
        box(f, -P, -L, y0 - 0.2, y0 + 1.0, -hw, hw, TI, top=False)
        box(f, L, P, y0 - 0.2, y0 + 1.0, -hw, hw, TI, top=False)
    stock_far(md, L, y0, y1, hw, OX, (-2.7, 2.7), top=top)

    def fallen_roof(h, x0, x1, y):
        p = [(x0 + 0.2, y - 0.9, -hw + 0.15), (x1 - 0.2, y - 0.5, -hw + 0.15), (x1 - 0.2, y - 0.2, hw - 0.15), (x0 + 0.2, y - 1.2, hw - 0.15)]
        poly(h, p, M["tarpaper"], (0, 1, 0))
        poly(h, p, CH, (0, -1, 0))
        box(h, (x0 + x1) / 2 - 0.8, (x0 + x1) / 2 + 0.8, y - 1.0, y - 0.2, -0.9, 0.9, OX)
    car_wreck(md, P, hw, y0, y1, OX, rng, roof=fallen_roof, trucks=(-2.7, 2.7), ribs=4)
    return md


def drum_x(m, x0, x1, y, z, r, k, n=12, cap0=True, cap1=True):
    """A drum along X (a boiler, a cylinder) from x0 to x1 about the line (y, z)."""
    d = Mesh()
    cylinder(d, 0, 0, r, x0, x1, n, k, top=k if cap1 else None, bottom=k if cap0 else None)
    put(m, d, rot(rz=-90), (0, y, z))


def driver(m, c, r, w, k, s, crank, n=22, spokes=14):
    """A spoked driving wheel about Z at c, its outer face toward s (1 the +Z side): the tyre and rim
    as a ring, the spokes and hub, a counterweight opposite the crank angle crank (radians)."""
    cx, cy, cz = c
    ri = r - 0.12
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        o0, o1 = (math.cos(a0), math.sin(a0)), (math.cos(a1), math.sin(a1))
        out = ((o0[0] + o1[0]) / 2, (o0[1] + o1[1]) / 2, 0)
        poly(m, [(cx + r * o0[0], cy + r * o0[1], cz - w / 2), (cx + r * o1[0], cy + r * o1[1], cz - w / 2),
                 (cx + r * o1[0], cy + r * o1[1], cz + w / 2), (cx + r * o0[0], cy + r * o0[1], cz + w / 2)], k, out)
        poly(m, [(cx + ri * o0[0], cy + ri * o0[1], cz - w / 2), (cx + ri * o1[0], cy + ri * o1[1], cz - w / 2),
                 (cx + ri * o1[0], cy + ri * o1[1], cz + w / 2), (cx + ri * o0[0], cy + ri * o0[1], cz + w / 2)], k, (-out[0], -out[1], 0))
        for zz in (-1, 1):
            z = cz + zz * w / 2
            poly(m, [(cx + ri * o0[0], cy + ri * o0[1], z), (cx + r * o0[0], cy + r * o0[1], z),
                     (cx + r * o1[0], cy + r * o1[1], z), (cx + ri * o1[0], cy + ri * o1[1], z)], k, (0, 0, zz))
    for i in range(spokes):
        a = 2 * math.pi * (i + 0.5) / spokes
        beam(m, (cx, cy, cz + s * 0.02), (cx + ri * math.cos(a), cy + ri * math.sin(a), cz + s * 0.02), k, 0.07)
    hub = Mesh()
    cylinder(hub, 0, 0, 0.2, -w / 2 - 0.04, w / 2 + 0.06, 8, k, top=k, bottom=k)
    put(m, hub, rot(rx=90) if s > 0 else rot(rx=-90), (cx, cy, cz))
    cw = [(cx + rr * math.cos(crank + math.pi + da), cy + rr * math.sin(crank + math.pi + da))
          for rr, da in ((ri, -0.85), (ri, -0.3), (ri, 0.3), (ri, 0.85))]
    inner = [(cx + 0.3 * math.cos(crank + math.pi + da), cy + 0.3 * math.sin(crank + math.pi + da)) for da in (0.85, -0.85)]
    z = cz + s * 0.05
    poly(m, [(px, py, z) for px, py in [inner[1]] + cw + [inner[0]]], k, (0, 0, s))


def locomotive():
    """A 2-8-0 Consolidation and its tender, 21.7 m over the couplers, graphite and oily black with a
    grey smokebox and a red-oxide cab roof: the boiler 1.86 m across in its bands, the smokebox and
    headlight, the stack, sand and steam domes, bell and whistle, handrails, the air pump; the cab; the
    cylinders and steam chests, crossheads, main and side rods on four pairs of spoked 1.4 m drivers
    quartered side to side; the pilot truck and the slatted pilot; the tender, lettered, on two trucks,
    heaped with coal."""
    rng = seeded("locomotive")
    md = Model()
    body, gear = Mesh(), [Mesh(), Mesh(), Mesh()]
    BX, CL, RX = 4.75, M["coal"], M["oxide"]
    hw = 1.45
    # The boiler, its bands, the smokebox with its door and headlight, stack, domes, bell, whistle.
    drum_x(body, -4.0, 3.9, 2.75, 0, 0.93, LB, n=16)
    for x in (-3.3, -2.0, -0.7, 0.6, 1.9, 3.2):
        drum_x(body, x - 0.05, x + 0.05, 2.75, 0, 0.955, ST, n=16)
    drum_x(body, 3.9, 5.0, 2.75, 0, 0.99, SB, n=16)
    drum_x(body, 5.0, 5.09, 2.75, 0, 0.78, SB, n=14)
    box(body, 5.09, 5.13, 2.0, 3.5, -0.05, 0.05, ST)
    K.face_on(body, (5.09, 3.05, 0), (1, 0, 0), -0.22, 0.22, -0.08, 0.08, M["letters_cab"], lift=0.03)
    box(body, 4.5, 5.15, 3.68, 4.2, -0.3, 0.3, LB, bottom=True)
    K.face_on(body, (5.15, 3.94, 0), (1, 0, 0), -0.2, 0.2, -0.2, 0.2, M["trim_white"])
    cylinder(body, 4.3, 0, 0.3, 3.5, 4.45, 12, LB)
    cylinder(body, 4.3, 0, 0.4, 4.3, 4.58, 12, LB, top=BK)
    cylinder(body, 1.2, 0, 0.45, 3.4, 4.0, 12, LB, top=LB, cone=0.2)
    cylinder(body, -1.0, 0, 0.42, 3.4, 3.9, 12, LB, top=LB, cone=0.2)
    cylinder(body, 2.6, 0, 0.2, 3.62, 3.95, 10, M["rust"], top=M["rust"], cone=0.08)
    beam(body, (2.6, 3.6, 0), (2.6, 3.7, 0), ST, 0.06)
    cylinder(body, -2.9, 0, 0.06, 3.6, 4.15, 6, ST, top=ST)
    for x in (-3.3, -3.0):
        cylinder(body, x, 0.3, 0.08, 3.6, 3.85, 6, ST, top=ST)
    for s in (-1, 1):
        beam(body, (-4.0, 3.05, s * 0.98), (4.6, 3.05, s * 0.98), ST, 0.035)
        for x in (-3.0, -1.0, 1.0, 3.0, 4.4):
            beam(body, (x, 3.0, s * 0.9), (x, 3.05, s * 0.98), ST, 0.03)
        beam(body, (1.2, 3.5, s * 0.3), (1.1, 1.0, s * 1.0), ST, 0.04)
    cylinder(body, 0.4, 1.18, 0.19, 1.95, 2.95, 8, ST, top=ST, bottom=ST)
    box(body, -4.0, -2.0, 1.6, 3.4, -0.95, 0.95, LB)
    box(body, -6.6, 5.6, 0.95, 1.6, -0.55, 0.55, LB, bottom=True)
    for s in (-1, 1):
        a, b = sorted((s * 1.0, s * 1.4))
        box(body, -4.0, 4.6, 1.85, 1.93, a, b, LB, bottom=True)
        box(body, -4.0, 4.6, 1.6, 1.85, a + (0.36 if s > 0 else 0), b - (0 if s > 0 else 0.36), LB)
    # The cab, its red-oxide roof.
    box(body, -6.6, -4.0, 1.6, 4.3, -hw, hw, LB, top=False, bottom=True)
    box(body, -6.85, -3.8, 4.3, 4.45, -hw - 0.15, hw + 0.15, RX, bottom=True)
    for s in (-1, 1):
        window(body, (-5.0, 3.3, s * hw), (0, 0, s), 0.9, 0.8, LB, GL, panes=(2, 1), proud=0.04)
        window(body, (-4.0, 3.6, s * 1.15), (1, 0, 0), 0.4, 0.6, LB, GL, panes=(1, 1), proud=0.04)
        K.face_on(body, (-5.9, 2.35, s * hw), (0, 0, s), -0.45, 0.45, -0.24, 0.24, M["letters_cab"])
        beam(body, (-6.62, 1.3, s * 1.2), (-6.62, 3.6, s * 1.2), ST, 0.04)
    # The cylinders, steam chests, guides and crossheads; the drivers quartered; the rods.
    for s in (-1, 1):
        drum_x(body, 2.4, 3.6, 1.15, s * 1.12, 0.38, LB, n=12)
        box(body, 2.5, 3.5, 1.5, 1.95, s * 0.95 - 0.22, s * 0.95 + 0.22, LB)
        for dy in (-0.12, 0.12):
            beam(body, (2.4, 1.15 + dy, s * 1.12), (0.6, 1.15 + dy, s * 1.12), ST, 0.05)
    g = gear[0]
    drivers = (-3.4, -1.85, -0.3, 1.25)
    axles = [Mesh() for _ in drivers]
    for s in (-1, 1):
        # Each side's rods and crosshead are parts of their own: rods0, main0, head0 the -Z side.
        side = (s + 1) // 2
        crank = LOCO_CRANKS[side]
        rods, main, cross = Mesh(), Mesh(), Mesh()
        pins = []
        for x, ax in zip(drivers, axles):
            driver(ax, (x, 0.7, s * 0.75), 0.7, 0.14, LB, s, crank)
            pins.append((x + LOCO_CRANK_R * math.cos(crank), 0.7 + LOCO_CRANK_R * math.sin(crank), s * 0.92))
        beam(rods, pins[0], pins[-1], ST, 0.09)
        head = (1.6 + LOCO_CRANK_R * math.cos(crank), 1.15, s * 1.02)
        box(cross, head[0] - 0.2, head[0] + 0.2, 1.0, 1.3, s * 1.02 - 0.09, s * 1.02 + 0.09, ST, bottom=True)
        beam(main, head, (pins[2][0], pins[2][1], s * 1.02), ST, 0.11)
        md.parts.update({"rods%d" % side: rods, "main%d" % side: main, "head%d" % side: cross})
        box(g, -3.4, 1.25, 0.62, 0.78, s * 0.86 - 0.04, s * 0.86 + 0.04, LB, bottom=True)
        # Brake shoes behind the drivers, the Walschaerts gear: the link, radius and eccentric rods.
        for x in drivers:
            box(g, x - 0.78, x - 0.66, 0.35, 1.0, s * 0.75 - 0.08, s * 0.75 + 0.08, TI, bottom=True)
        box(g, -0.55, -0.25, 1.1, 2.0, s * 1.18 - 0.05, s * 1.18 + 0.05, ST, bottom=True)
        beam(g, (-0.4, 1.55, s * 1.18), (2.3, 1.6, s * 1.18), ST, 0.06)
        beam(g, (-0.4, 1.3, s * 1.14), (pins[2][0] + 0.15, 0.95, s * 1.1), ST, 0.06)
        beam(g, (head[0], 1.3, s * 1.08), (head[0] + 0.1, 2.0, s * 1.12), ST, 0.05)
        beam(g, (head[0] + 0.1, 2.0, s * 1.12), (2.3, 1.6, s * 1.18), ST, 0.05)
        # The steam pipe from the smokebox down to the cylinder.
        beam(body, (4.2, 2.4, s * 0.7), (3.0, 1.55, s * 1.0), LB, 0.2)
        wheel(g, (3.55, 0.42, s * 0.75), 0.42, 0.14, TI, n=12)
    box(g, 3.2, 3.9, 0.35, 0.75, -0.9, 0.9, TI, bottom=True)
    # The pilot: a beam, slats raking down to the rail, the coupler.
    box(body, 5.13, 5.4, 1.0, 1.4, -1.4, 1.4, LB, bottom=True)
    for z in np.linspace(-1.2, 1.2, 9):
        beam(body, (5.35, 1.3, z), (6.15, 0.12, z * 0.72), LB, 0.08)
    beam(body, (6.15, 0.12, -0.9), (6.15, 0.12, 0.9), LB, 0.1)
    for s in (-1, 1):
        beam(body, (5.35, 1.3, s * 1.35), (6.15, 0.12, s * 0.9), LB, 0.1)
    coupler(body, 5.4, 1, y=0.88, k=TI)
    # The tender: its tank, the coal boards and heap, the hatch, frame, ladder and lettering.
    T0, T1 = -15.6, -7.2
    tub(body, T0, T1, 1.2, 3.5, -hw, hw, LB, t=0.08, floor=2.9, floor_k=CL)
    for s in (-1, 1):
        poly(body, [(T1 - 3.2, 3.5, s * hw), (T1, 3.5, s * hw), (T1, 4.0, s * (hw - 0.15)), (T1 - 3.2, 4.0, s * (hw - 0.15))], LB, (0, 0.3, s))
        K.face_on(body, ((T0 + T1) / 2, 2.4, s * hw), (0, 0, s), -1.7, 1.7, -0.33, 0.33, M["letters_tender"], lift=0.012)
    for cx in (-9.6, -11.4):
        heap(body, CL, cx, 0.0, 1.1, 3.95, rng, n=8, y=2.9)
    cylinder(body, -14.2, 0.0, 0.4, 3.5, 3.65, 10, LB, top=LB)
    box(body, T0 - 0.2, T1 + 0.3, 0.95, 1.2, -1.35, 1.35, LB, bottom=True)
    box(body, T1, -6.6, 1.0, 1.25, -0.2, 0.2, ST, bottom=True)
    for dz in (-0.35, 0.35):
        beam(body, (T0 - 0.06, 1.2, dz), (T0 - 0.06, 3.5, dz), ST, 0.04)
    for y in np.arange(1.5, 3.4, 0.4):
        beam(body, (T0 - 0.06, y, -0.35), (T0 - 0.06, y, 0.35), ST, 0.035)
    coupler(body, T0 - 0.2, -1, y=0.88, k=TI)
    truck(gear[1], -13.8)
    truck(gear[2], -9.0)
    md.parts.update(("axle%d" % i, ax) for i, ax in enumerate(axles))
    md.parts.update({"truck0": gear[1], "truck1": gear[2]})
    md.parts = {name: moved(p, None, (BX, 0, 0)) for name, p in md.parts.items()}
    put(md.near, moved(gear[0], None, (BX, 0, 0)))
    put(md.near, moved(body, None, (BX, 0, 0)))
    f = md.far
    drum_x(f, -4.0 + BX, 3.9 + BX, 2.75, 0, 0.95, LB, n=6)
    drum_x(f, 3.9 + BX, 5.0 + BX, 2.75, 0, 0.99, SB, n=6)
    box(f, -6.6 + BX, -4.0 + BX, 1.6, 4.3, -hw, hw, LB, top=False)
    poly(f, [(-6.85 + BX, 4.4, -hw), (-3.8 + BX, 4.4, -hw), (-3.8 + BX, 4.4, hw), (-6.85 + BX, 4.4, hw)], RX, UP)
    box(f, -6.6 + BX, 5.6 + BX, 0, 1.8, -1.1, 1.1, LB, top=False)
    box(f, 4.0 + BX, 4.6 + BX, 3.4, 4.55, -0.3, 0.3, LB)
    box(f, T0 + BX, T1 + BX, 0, 3.5, -hw, hw, LB, top=False)
    poly(f, [(T0 + BX, 3.5, -hw), (T1 + BX, 3.5, -hw), (T1 + BX, 3.5, hw), (T0 + BX, 3.5, hw)], CL, UP)
    md.cols += [col_box(-6.9 + BX, 6.2 + BX, 0, 4.6, -hw - 0.15, hw + 0.15), col_box(T0 - 0.55 + BX, T1 + BX, 0, 3.95, -hw, hw)]
    # The wreck: the engine off its drivers and burnt, the boiler on the frame and the cab torn, the
    # tender on its side; four drivers and a truck lying by them.
    W = md.wreck
    eng = Mesh()
    drum_x(eng, -4.0, 5.0, 1.9, 0, 0.93, LB, n=10)
    cylinder(eng, 4.3, 0, 0.3, 2.7, 3.5, 8, LB)
    box(eng, -6.6, 5.4, 0.1, 0.95, -0.6, 0.6, LB)
    cab = Mesh()
    box(cab, -6.6, -4.0, 0.8, 2.6, -hw, hw, LB, top=False)
    put(eng, cab)
    slab(eng, RX, 2.9, 3.0, rot(0, 0, 18), (-5.4, 2.4, 0.2))
    for s in (-1, 1):
        drum_x(eng, 2.4, 3.6, 0.6, s * 1.12, 0.38, LB, n=8)
    put(W, lay(charred(eng, rng, 0.5), rot(rx=9, ry=6), (BX, 0, -0.6), sink=0.1))
    ten = Mesh()
    tub(ten, T0, T1, 1.2, 3.5, -hw, hw, LB, t=0.08, floor=2.9, floor_k=CL)
    put(W, lay(charred(ten, rng, 0.4), rot(rx=82, ry=-4), (BX, 0, -0.9), sink=0.1))
    for i in range(4):
        dw = Mesh()
        driver(dw, (0, 0, 0), 0.7, 0.14, CH if i % 2 else LB, 1, 0.0)
        put(W, lay(dw, rot(rx=rng.uniform(70, 95), ry=rng.uniform(0, 180)), (BX - 3.0 + 1.6 * i, 0, 2.3 + rng.uniform(0, 1.2)), sink=0.0))
        wheel(W, (BX - 3.4 + 1.55 * i, 0.55, -1.35), 0.7, 0.14, CH, n=12)
    for s in (-1, 1):
        beam(W, (BX - 3.6, 0.1, s * 0.6 + 3.6), (BX + 1.2, 0.12, s * 0.9 + 3.4), ST, 0.09)
    for z in np.linspace(-1.2, 1.2, 7):
        beam(W, (BX + 5.5, 1.0, z - 0.6), (BX + 6.4, 0.1, z * 0.7 - 0.2 + rng.uniform(-0.3, 0.3)), CH, 0.08)
    for x, r, h in ((4.3, 0.3, 0.9), (1.2, 0.45, 0.55), (-1.0, 0.42, 0.5)):
        cylinder(W, x + BX, -0.6 + rng.uniform(-0.1, 0.1), r, 2.7, 2.7 + h, 10, CH, top=CH)
    tw2 = Mesh()
    truck_lo(tw2, 0.0)
    put(W, lay(tw2, rot(rx=80, ry=-10), (T1 + BX - 1.0, 0, -4.2), sink=0.0))
    tw = Mesh()
    truck_lo(tw, 0.0)
    put(W, lay(tw, rot(ry=24), (T0 + BX + 1.0, 0, 2.6), sink=0.0))
    for x in np.linspace(T0 + BX + 1.5, T1 + BX - 1.0, 3):
        heap(W, CL, x + rng.uniform(-0.6, 0.6), -3.4, 1.7, 1.0, rng)
    lo, hi = bounds(W)
    scorch(W, (lo[0], hi[0], -3.5, 3.5), s=1.1)
    md.debris += scatter(rng, (lo[0], hi[0], -2.0, 2.0), [LB, CH, TI], 5, big=0.9)
    F = md.wreck_far
    scorch(F, (lo[0], hi[0], -3.5, 3.5), s=1.1, n=8)
    box(F, -6.6 + BX, 5.4 + BX, 0, 2.8, -1.0, 1.0, LB)
    box(F, T0 + BX, T1 + BX, 0, 2.9, -3.3, -0.6, LB)
    md.wreck_cols += [col_box(-6.6 + BX, 5.4 + BX, 0, 2.8, -1.4, 1.2), col_box(T0 + BX, T1 + BX, 0, 2.9, -3.4, -0.6)]
    return md


# ---- the table: file name to (builder, row label, standing atlas size, wreck atlas size or 0 for a variant)

MODELS = [
    ("company_house", lambda: company_house("company_house"), "Company house (white)", 1024, 512),
    ("company_house_2", lambda: company_house("company_house_2"), "Company house 2 (ochre)", 1024, 0),
    ("company_house_3", lambda: company_house("company_house_3"), "Company house 3 (board and batten)", 1024, 0),
    ("company_store", company_store, "Company store", 1024, 512),
    ("church", church, "Church", 1024, 512),
    ("depot", depot, "Depot", 1024, 512),
    ("water_tower", water_tower, "Water tower", 1024, 512),
    ("tipple", tipple, "Tipple, gallery and slate conveyor", 2048, 1024),
    ("headframe", headframe, "Headframe and hoist house", 1024, 512),
    ("powerhouse", powerhouse, "Powerhouse and stack", 1024, 512),
    ("hopper_loaded", lambda: hopper("hopper_loaded"), "Hopper, loaded", 1024, 256),
    ("hopper_empty", lambda: hopper("hopper_empty"), "Hopper, empty", 1024, 256),
    ("boxcar", boxcar, "Boxcar", 1024, 256),
    ("caboose", caboose, "Caboose", 1024, 256),
    ("locomotive", locomotive, "2-8-0 locomotive and tender", 2048, 512),
]

# The models whose windows light at dusk and night: the houses and the town's buildings, not the works or the train.
LIT = ("company_house", "company_house_2", "company_house_3", "company_store", "church", "depot")


def look(albedo, ao, grime, relief):
    """The baked colour: occlusion, coal dust and splash at the foot, the photo's relief lit from above."""
    shade = 0.32 + 0.68 * ao
    lift = np.clip(1.0 + 0.9 * relief, 0.65, 1.35)
    dust = 0.45 * np.clip(grime, 0.0, 1.0)
    col = albedo * (shade * lift)[:, :, None]
    return col * (1 - dust[:, :, None]) + np.array((0.025, 0.024, 0.022)) * dust[:, :, None]


def photos(folder):
    """Each material's colour and normal, recoloured, from the Poly Haven downloads in folder."""
    import model_bake as B
    out, by = [], {}
    for stem, asset, tile, tint, paint, cover in MATS:
        if isinstance(asset, tuple):
            under = by[asset[0]]
            colour = lettering(under.colour, asset[1])
            normal = None if under.normal is None else under.normal[:colour.shape[0], :colour.shape[1]]
            out.append(B.Photo(stem, colour, normal, tile))
            by[stem] = out[-1]
            continue
        if asset is None:
            colour = np.ones((8, 8, 3)) * np.array(tint)
            out.append(B.Photo(stem, colour, None, tile))
            continue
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
    p.add_argument("--render", help="folder for the contact-sheet cells (a coal_town/ folder is made in it)")
    p.add_argument("--data-root", default=os.environ.get("CSVM_DATA_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(HERE))))
    p.add_argument("--photos", help="the Poly Haven downloads (MATERIALS.md); default <data-root>/.scratchKeep/appalachia-brief/e11/polyhaven")
    p.add_argument("--chapter")
    p.add_argument("--panes", action="store_true", help="write only the lit models' <model>.panes.json, with no bake")
    return p.parse_args(argv)


def main():
    import model_bake as B
    args = parse_args()
    if args.panes:
        for name, build, *_ in MODELS:
            if name in LIT and (not args.only or name in args.only):
                print("COAL_TOWN %s: %d window(s)" % (name, K.write_panes(os.path.join(args.out, name + ".panes.json"), build().near, {GL: [(0, 0, 1, 1)]})))
        return
    folder = args.photos or os.path.join(args.data_root, ".scratchKeep", "appalachia-brief", "e11", "polyhaven")
    if not os.path.isdir(folder):
        raise SystemExit("no Poly Haven downloads at %s (MATERIALS.md says how to fetch them)" % folder)
    vb.reset_scene()
    os.makedirs(args.out, exist_ok=True)
    mats = [B.material(p) for p in photos(folder)]
    col_mat = bpy.data.materials.new("collision")
    B.setup()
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
        parts = [o for o in objs if role[o] in md.parts]
        B.bake(name, [pick["near0"] + parts, pick["far"]], near_size, args.out, everything, look, shrink=pick["far"])
        if wreck_size:
            B.bake(name + "_wreck", [pick["wreck_near0"] + pick["debris"], pick["wreck_far"]], wreck_size,
                   args.out, everything, look, normal=False, shrink=pick["wreck_far"])
        if name == "powerhouse":
            # The stack's mouth for a smoke effect: an empty, (x, -z, y) in Blender's frame.
            mark = bpy.data.objects.new("smoke0", None)
            mark.location = (STACK_TOP[0], -STACK_TOP[2], STACK_TOP[1])
            bpy.context.scene.collection.objects.link(mark)
            objs.append(mark)
            role[mark] = "smoke0"
        path = cb.export(objs, args.out, "", name, image_format="NONE")
        print("COAL_TOWN %s: near0 %d, far %d, collision %d hull(s)%s; %s (%d bytes)" % (
            name, md.near.triangles(), md.far.triangles(), len(md.cols),
            "" if not wreck_size else "; wreck_near0 %d, wreck_far %d, debris %d piece(s) %d, wreck_collision %d" % (
                md.wreck.triangles(), md.wreck_far.triangles(), len(md.debris),
                sum(d.triangles() for d in md.debris), len(md.wreck_cols)),
            path, os.path.getsize(path)))
        for o in objs:
            o.name = name + "|" + role[o]
        built[name] = objs
    if args.render:
        import coal_town_render
        coal_town_render.render_all(built, os.path.join(args.render, "coal_town"), mats, MINE, TRACKS)


# setpieces.py imports this module for its building blocks; Blender runs a --python script as __main__.
if __name__ == "__main__":
    main()
