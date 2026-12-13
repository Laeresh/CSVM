"""Generates the Appalachian ridge forest's trees under APPALACHIA/ in three tiers, and APPALACHIA/palette.json, the
crown tints, the species mix and the tiers the forest draws them by. No chapter's tree is used: every model is built
here.

Species: oak, maple, hickory, poplar (the yellow hardwoods: tulip poplar, birch and the rest), pine (pitch or Virginia),
hemlock and chestnut (a dead grey chestnut snag). Each shape (oak, oak2) is one skeleton drawn at three tiers:

- <shape>_hero, near the eye: a curving trunk, main limbs and secondary branches carrying a crown of cupped leaf-cluster
  cards, alpha-tested, so the crown's edge is ragged and the sky shows through it.
- <shape>, the middle tier and the Deck's near tree: the same trunk and limbs, fewer and larger cards on the same crown.
- <species>_far, the stand-in: the crown's lobes as caps on a mottled disc with a ragged rim, no trunk, normals taken
  from the whole crown so a canopy of them shades as one rolling surface.

The broadleaf leaves are neutral grey: the crown's colour is the instance tint the forest gives each tree, decoded from
sRGB and multiplied in as VegetationModels' shader does. Wood stays out of the tint: every model keeps its bark in the
atlas' top-right quarter (Godot UV u >= 0.5, v <= 0.5), which the drawing leaves untinted. The pine and hemlock carry
their colour in the texture and take tints near white. A leaf card's normals lean out from the crown's centre, so the
game's sun term shades the crown as one mass, and the clusters deep in a crown sample a darker copy of the leaf cell,
the only shade a model gets in a game that casts none on trees.

Atlas cells (Blender UV, v up): outer leaves (0, 0), inner leaves (0.5, 0), the stand-in's canopy disc (0, 0.5), bark
(0.5, 0.5). The hero carries the atlas at 512 px, the middle tier and the stand-in a 256 px copy. Usage and conventions:
veg_blender.py.
"""

import json
import math
import os
import sys

# No __pycache__ beside the shipped models.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

import veg_blender as vb  # noqa: E402

FOLDER = "APPALACHIA"
S, C = 512, 256
OUTER, INNER, CANOPY, WOOD = (0.0, 0.0), (0.5, 0.0), (0.0, 0.5), (0.5, 0.5)
# The wood quarter in Godot UV (u0, v0, u1, v1): Blender's top-right quarter, v flipped by the exporter.
WOOD_UV = (0.5, 0.0, 1.0, 0.5)
# The broadleaf texture's mean leaf grey (sRGB). A tint is the crown's body colour over it.
BODY = 0.5
# The share of each crown colour's chroma taken away: the forest reads muted at stand scale.
CALM = 0.22
UP = Vector((0, 0, 1))

# Bark (dark, body, light), sRGB.
OAK_BARK = ((0.07, 0.065, 0.06), (0.18, 0.17, 0.155), (0.30, 0.28, 0.26))
MAPLE_BARK = ((0.09, 0.085, 0.08), (0.22, 0.21, 0.20), (0.34, 0.33, 0.31))
HICKORY_BARK = ((0.08, 0.075, 0.07), (0.20, 0.19, 0.175), (0.33, 0.31, 0.29))
POPLAR_BARK = ((0.10, 0.10, 0.09), (0.25, 0.245, 0.225), (0.38, 0.37, 0.34))
PINE_BARK = ((0.09, 0.07, 0.06), (0.23, 0.18, 0.14), (0.35, 0.28, 0.22))
HEMLOCK_BARK = ((0.10, 0.07, 0.06), (0.23, 0.17, 0.14), (0.34, 0.26, 0.21))
# Old silvered chestnut wood in shade: grey-brown, darker than a pale grey, so the bark tint lifts it to a dead grey
# tree and not a white spot on the canopy.
SNAG_BARK = ((0.07, 0.065, 0.06), (0.33, 0.31, 0.285), (0.52, 0.505, 0.47))
# The snag's bark cell from this v up is a step darker: its limbs and spikes sample it, the trunk the rest.
LIMB_V = 0.72

# Leaf shapes: length in texels of a 256 cell, width over length, the outline (oak lobes, maple points).
LEAF = {
    "oak": {"len": 21.0, "aspect": 0.5, "kind": "lobed", "n": 330},
    "maple": {"len": 22.0, "aspect": 1.0, "kind": "palmate", "n": 300},
    "hickory": {"len": 17.0, "aspect": 0.34, "kind": "ellipse", "n": 520},
    "poplar": {"len": 20.0, "aspect": 0.8, "kind": "ellipse", "n": 330},
}

# Broadleaf shapes. TUNE in game. height: the top; crown: centre height and horizontal and vertical radii; clear: the
# first limb's height; limbs: count and their rise in degrees; lobe: a limb's lobe radius over the crown's; branches:
# secondaries a limb; clusters: the hero's cards and their edge in metres; mid: the middle tier's.
SHAPES = {
    "oak": {"seed": 201, "bark": OAK_BARK, "trunk": (0.44, 0.20), "crown": (11.6, 6.0, 4.3), "clear": 4.2,
            "limbs": (5, 22, 48), "lobe": 0.5, "branches": 4, "clusters": (240, 1.85), "mid": (50, 3.4)},
    "oak2": {"seed": 202, "bark": OAK_BARK, "trunk": (0.42, 0.20), "crown": (12.4, 5.3, 4.6), "clear": 5.0,
             "limbs": (4, 30, 55), "lobe": 0.52, "branches": 4, "clusters": (220, 1.85), "mid": (46, 3.4)},
    "maple": {"seed": 211, "bark": MAPLE_BARK, "trunk": (0.32, 0.16), "crown": (10.2, 4.8, 4.5), "clear": 3.4,
              "limbs": (5, 38, 62), "lobe": 0.54, "branches": 4, "clusters": (230, 1.6), "mid": (48, 3.0)},
    "maple2": {"seed": 212, "bark": MAPLE_BARK, "trunk": (0.30, 0.15), "crown": (10.8, 4.3, 4.8), "clear": 3.8,
               "limbs": (4, 42, 66), "lobe": 0.56, "branches": 4, "clusters": (210, 1.6), "mid": (44, 3.0)},
    "hickory": {"seed": 221, "bark": HICKORY_BARK, "trunk": (0.34, 0.15), "crown": (15.0, 4.1, 4.8), "clear": 7.0,
                "limbs": (4, 48, 70), "lobe": 0.52, "branches": 4, "clusters": (200, 1.6), "mid": (42, 3.0)},
    "hickory2": {"seed": 222, "bark": HICKORY_BARK, "trunk": (0.33, 0.15), "crown": (14.2, 3.8, 4.6), "clear": 6.5,
                 "limbs": (4, 50, 72), "lobe": 0.54, "branches": 3, "clusters": (180, 1.6), "mid": (38, 3.0)},
    "poplar": {"seed": 231, "bark": POPLAR_BARK, "trunk": (0.40, 0.16), "crown": (19.6, 3.9, 4.4), "clear": 12.0,
               "limbs": (4, 50, 72), "lobe": 0.52, "branches": 4, "clusters": (190, 1.6), "mid": (40, 3.0)},
    "poplar2": {"seed": 232, "bark": POPLAR_BARK, "trunk": (0.38, 0.16), "crown": (18.4, 3.6, 4.6), "clear": 11.0,
                "limbs": (4, 52, 74), "lobe": 0.54, "branches": 3, "clusters": (180, 1.6), "mid": (38, 3.0)},
}
# Pitch and Virginia pine on a dry crest: bare for the lower 40 % or so, then limbs in loose whorls, each carrying
# rounded, slightly drooping needle masses; the top flattens with age. limbs: count, whorl size; mass: radius, cards.
PINE = {
    "pine": {"seed": 241, "height": 16.0, "trunk": (0.30, 0.07), "clear": 0.42, "limbs": (9, 3), "len": (2.4, 4.2),
             "rise": (-12, 16), "crook": 0.35, "mass": (1.15, 34), "mid": (3, 2.2)},
    "pine2": {"seed": 242, "height": 14.0, "trunk": (0.28, 0.07), "clear": 0.36, "limbs": (8, 2), "len": (2.6, 4.6),
              "rise": (-16, 12), "crook": 0.6, "mass": (1.2, 34), "mid": (3, 2.3)},
}
# Needle colours (sRGB): dark root, sunlit body, new growth at the tips, rusty dead needles inside the masses.
PINE_COLOURS = ((0.035, 0.060, 0.045), (0.105, 0.150, 0.090), (0.200, 0.250, 0.125))
PINE_NEW = (0.265, 0.305, 0.150)
PINE_RUST = (0.245, 0.140, 0.075)
# The stand-in's top is a step lighter and bluer than the needles: haze lifts conifers toward the oaks at range.
PINE_FAR = ((0.070, 0.100, 0.085), (0.135, 0.175, 0.130), (0.235, 0.275, 0.185))
HEMLOCK = {"seed": 251, "height": 17.0, "trunk": (0.36, 0.06), "base": 3.6, "z0": 1.2, "step": 0.8, "per": 6,
           "droop": 0.4, "width": 2.0, "mid": (1.5, 5, 1.4)}
HEMLOCK_COLOURS = ((0.030, 0.055, 0.045), (0.085, 0.130, 0.100), (0.170, 0.220, 0.160))
HEMLOCK_TIP = (0.250, 0.310, 0.195)
HEMLOCK_FAR = ((0.065, 0.100, 0.090), (0.125, 0.165, 0.140), (0.225, 0.265, 0.210))
SNAGS = {
    "chestnut": {"seed": 261, "height": 15.0, "trunk": (0.55, 0.28), "limbs": [(9.5, 2.6, 25), (11.4, 1.4, 40),
                 (12.8, 3.2, 20), (13.6, 1.0, 50)], "spikes": (1.8, 2.8)},
    "chestnut2": {"seed": 262, "height": 12.5, "trunk": (0.50, 0.30), "limbs": [(8.0, 1.8, 30), (10.6, 2.9, 15),
                  (11.6, 1.2, 45)], "spikes": (1.2, 2.2)},
}

# Crown colours as each tree's body colour (sRGB, the mid tone of a sunlit crown) and its share of the species, from the
# least to the most turned. Early autumn, calm: dull greens and olives first, bronze and tan next, gold and dull orange
# scattered, a few dark brick and maroon crowns. Value varies more than hue. TUNE against the game.
PALETTE = {
    "oak": [("green-dark", (0.135, 0.165, 0.090), 0.24), ("green", (0.170, 0.200, 0.105), 0.20),
            ("olive", (0.185, 0.200, 0.110), 0.16), ("bronze", (0.215, 0.180, 0.115), 0.20),
            ("tan", (0.245, 0.210, 0.145), 0.13), ("brick", (0.235, 0.135, 0.100), 0.07)],
    "maple": [("green", (0.150, 0.185, 0.095), 0.32), ("yellow-green", (0.190, 0.205, 0.108), 0.20),
              ("dull-orange", (0.255, 0.180, 0.105), 0.22), ("gold", (0.255, 0.222, 0.115), 0.08),
              ("maroon", (0.215, 0.100, 0.090), 0.18)],
    "hickory": [("green", (0.165, 0.195, 0.100), 0.38), ("yellow-green", (0.190, 0.205, 0.108), 0.27),
                ("gold", (0.260, 0.228, 0.115), 0.35)],
    "poplar": [("green", (0.175, 0.205, 0.105), 0.36), ("yellow-green", (0.190, 0.205, 0.110), 0.32),
               ("yellow", (0.260, 0.240, 0.125), 0.26), ("maroon", (0.210, 0.100, 0.090), 0.06)],
}
# Textured species: their tints, sRGB, near white; value varies, hue barely.
TINTS = {
    "pine": [("deep", (0.78, 0.79, 0.80), 0.3), ("plain", (0.90, 0.91, 0.91), 0.4), ("light", (1.0, 1.0, 0.93), 0.3)],
    "hemlock": [("deep", (0.78, 0.80, 0.82), 0.35), ("plain", (0.90, 0.91, 0.93), 0.35), ("blue", (0.97, 0.99, 1.0), 0.3)],
    "chestnut": [("grey", (1.0, 1.0, 1.0), 1.0)],
}
# Each colour's class, for the shares the user set: green, bronze (bronze, tan, dull yellow-green), gold (gold to
# orange), red (dark brick and maroon), grey (the dead snags).
CLASS = {"green-dark": "green", "green": "green", "olive": "green", "deep": "green", "plain": "green", "light": "green",
         "blue": "green",
         "bronze": "bronze", "tan": "bronze", "yellow-green": "bronze", "dull-orange": "gold", "gold": "gold",
         "yellow": "gold", "brick": "red", "maroon": "red", "grey": "grey"}
# Decision 18's shares and decision 20's ground.
MIX = {
    "oak": (0.40, "everywhere, most on dry flanks and crests"),
    "maple": (0.15, "moist slopes, hollows, forest edges"),
    "hickory": (0.10, "middle slopes"),
    "poplar": (0.10, "coves, hollows and edges"),
    "pine": (0.12, "dry crests, rocky ground, old fields"),
    "hemlock": (0.08, "hollows, north faces, creek sides"),
    "chestnut": (0.05, "scattered, more on upper slopes"),
}
# The tiers' handover distances in metres, a suggestion for the forest cover: hero inside HERO_M, the middle tier to
# the 3D band's end, the stand-in past it. The Deck draws no hero.
HERO_M = 150.0
# Placement for the forest cover, written into palette.json: the models carry no placement of their own.
NOTES = {
    "tiers": "hero inside hero_m; mid from hero_m to the 3D band's end; far beyond. The Deck draws mid near and far "
             "beyond, no hero. Keep a tree's variant index across tiers: hero[i] and mid[i] are one shape.",
    "tint": "Pick a tint stop per tree by the weights, biased to upper slopes and to groups; brightness jitter about "
            "10 % for broadleaves and 16 % for pine and hemlock. The tint must not reach wood_uv.",
    "pine": "Dry crest knobs and rock outcrops, mixed with oaks: about one tree in three to one in two on the driest "
            "knobs, thinning fast down the flank. Irregular clumps of a few to a few dozen along the crest, never a "
            "continuous stripe.",
    "hemlock": "Hollows and creek lines as ragged ribbons, and north-facing coves; about half and half with "
               "hardwoods at the ribbon's edges.",
    "chestnut": "The odd snag, scattered, a little more often on upper slopes; never a row along the crest.",
}


def lin(c):
    c = np.asarray(c, np.float64)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def srgb(c):
    c = np.clip(np.asarray(c, np.float64), 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def tint_of(body):
    """The instance tint (sRGB) that turns the neutral leaf body into body, as the shader multiplies in linear, after
    taking CALM of the body's chroma away."""
    b = lin(body)
    grey = 0.2126 * b[0] + 0.7152 * b[1] + 0.0722 * b[2]
    b = grey + (b - grey) * (1 - CALM)
    return tuple(round(float(x), 4) for x in srgb(b / lin(BODY)))


# ---- Textures (rows bottom up, as make_image takes them) ----

def shade(cols, v):
    dark, mid, high = (np.array(c, np.float32) for c in cols)
    t = np.clip(v, 0.0, 1.0)[..., None]
    return np.where(t < 0.5, dark + (mid - dark) * (t / 0.5), mid + (high - mid) * ((t - 0.5) / 0.5))


def blob_noise(rng, n, passes):
    a = rng.standard_normal((n, n)).astype(np.float32)
    for _ in range(passes):
        a = (a + np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 5
    return a / a.std()


def stamp(val, alpha, cx, cy, half, inside, value):
    """Writes value where inside(dx, dy) holds, in the box of half-size half round (cx, cy)."""
    x0, x1 = max(0, int(cx - half)), min(C, int(cx + half) + 1)
    y0, y1 = max(0, int(cy - half)), min(C, int(cy + half) + 1)
    if x0 >= x1 or y0 >= y1:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
    m = inside(xx + 0.5 - cx, yy + 0.5 - cy)
    v = value(xx + 0.5 - cx, yy + 0.5 - cy)
    val[y0:y1, x0:x1] = np.where(m, v, val[y0:y1, x0:x1])
    alpha[y0:y1, x0:x1] = np.where(m, 1.0, alpha[y0:y1, x0:x1])


def leaf_spray(rng, leaf):
    """A cluster of leaves on a 256 cell: leaves scattered over a disc, denser at its middle, each its own value, a
    lighter tip and a dark midrib. The disc's edge is the leaves' own, so the card's outline is ragged."""
    val, alpha = np.zeros((C, C), np.float32), np.zeros((C, C), np.float32)
    L, asp = leaf["len"], leaf["aspect"]
    for _ in range(leaf["n"]):
        r = 0.43 * C * math.sqrt(rng.uniform()) ** 0.8
        a = rng.uniform(0, 2 * math.pi)
        cx, cy = C / 2 + r * math.cos(a), C / 2 + r * math.sin(a)
        # Leaves point outward from the twig, give or take.
        th = a + rng.uniform(-0.7, 0.7)
        ln = L * rng.uniform(0.8, 1.2)
        ca, sa = math.cos(th), math.sin(th)
        base = rng.uniform(0.30, 0.74)

        def local(dx, dy):
            return (dx * ca + dy * sa) / ln, (-dx * sa + dy * ca) / ln

        def inside(dx, dy):
            u, w = local(dx, dy)
            if leaf["kind"] == "palmate":
                rr = np.hypot(u, w)
                ang = np.arctan2(w, u)
                return rr < 0.5 * (0.62 + 0.38 * np.abs(np.cos(2.5 * ang)) ** 0.6)
            half = 0.5 * asp * np.sqrt(np.clip(1 - (2 * u) ** 2, 0, 1))
            if leaf["kind"] == "lobed":
                half *= 0.78 + 0.32 * np.cos(2 * math.pi * 3.5 * u)
            return np.abs(w) < half

        def value(dx, dy):
            u, w = local(dx, dy)
            return base + 0.10 * u - 0.10 * (np.abs(w) < 0.035)

        stamp(val, alpha, cx, cy, ln * 0.7, inside, value)
    return val, alpha


def needle_spray(rng, inner):
    """A pine's needle mass on a 256 cell, as rgb: bursts of long needles radiating from twig ends, dark at their roots,
    light new growth at the outer tips, rusty dead needles deep in the mass (more of them on the inner cell)."""
    rgb, alpha = np.zeros((C, C, 3), np.float32), np.zeros((C, C), np.float32)
    new, rust = np.array(PINE_NEW, np.float32), np.array(PINE_RUST, np.float32)
    centres = [(C / 2, C / 2)] + [(C / 2 + r * math.cos(a), C / 2 + r * math.sin(a))
                                  for r, a in zip(rng.uniform(0.12, 0.26, 8) * C, rng.uniform(0, 2 * math.pi, 8))]
    # Dead needles first, so the green ones lie over them.
    for dead in (True, False):
        for cx, cy in centres:
            reach = rng.uniform(0.17, 0.26) * C
            fresh = rng.uniform() < 0.6
            for _ in range(70 if not dead else (34 if inner else 12)):
                a = rng.uniform(0, 2 * math.pi)
                ln = reach * rng.uniform(0.6 if not dead else 0.3, 1.0 if not dead else 0.6)
                t = np.linspace(0, 1, int(ln * 1.5))
                xs = np.clip((cx + t * ln * math.cos(a)).astype(int), 0, C - 2)
                ys = np.clip((cy + t * ln * math.sin(a)).astype(int), 0, C - 1)
                if dead:
                    col = rust[None] * rng.uniform(0.7, 1.15)
                else:
                    col = shade(PINE_COLOURS, (0.15 + 0.7 * t) * rng.uniform(0.7, 1.1))
                    if fresh:
                        k = np.clip((t - 0.65) / 0.35, 0, 1)[:, None]
                        col = col * (1 - k) + new[None] * k
                for ox in (0, 1):
                    rgb[ys, xs + ox] = col
                    alpha[ys, xs + ox] = 1.0
    return rgb, alpha


def hemlock_spray(rng, dim=1.0):
    """A hemlock's flat spray along v as rgb: fronds side by side, each a stem lined with short flat needles that
    shorten to its tip, set a little forward; the outer half pales to the lighter new growth, so each layer of
    branches shows its lacy edge against the dark one under it."""
    val, alpha = hemlock_fronds(rng)
    tip = np.clip((np.arange(C, dtype=np.float32)[:, None] / C - 0.35) / 0.5, 0, 1) ** 1.2
    tip = tip * (0.6 + 0.4 * (blob_noise(rng, C, 3) > -0.3))
    rgb = shade(HEMLOCK_COLOURS, val * dim)
    rgb = rgb * (1 - tip[..., None]) + np.array(HEMLOCK_TIP, np.float32) * (0.8 + 0.4 * val[..., None]) * tip[..., None]
    return rgb, alpha


def hemlock_fronds(rng):
    val, alpha = np.zeros((C, C), np.float32), np.zeros((C, C), np.float32)
    for f in range(6):
        x0 = C * (0.16 + 0.68 * f / 5) + rng.uniform(-8, 8)
        bend = rng.uniform(-0.3, 0.3)
        top = C * rng.uniform(0.8, 0.97)
        for y in np.arange(3.0, top, 1.8):
            t = y / top
            x = x0 + bend * (y * y) / C
            # Long enough that neighbouring fronds overlap: a thin spray loses its cutout in the mips.
            ln = 24 * (1 - t) + 9
            for side in (-1, 1):
                nx, ny = side * math.sin(math.radians(64)), math.cos(math.radians(64))
                cx, cy = x + 0.5 * ln * nx, y + 0.5 * ln * ny
                b = rng.uniform(0.4, 0.85)

                def inside(dx, dy, nx=nx, ny=ny, ln=ln):
                    u, w = (dx * nx + dy * ny) / ln, (-dx * ny + dy * nx) / ln
                    return (2 * u) ** 2 + (w / 0.14) ** 2 < 1

                stamp(val, alpha, cx, cy, ln * 0.6, inside, lambda dx, dy, b=b: b + 0 * dx)
    return val, alpha

def canopy_disc(rng, dark):
    """The stand-in's crown seen from above: clumps of foliage over a disc, lit at its middle, darker to its rim, the
    rim broken by clumps standing out and gaps falling in."""
    val, alpha = np.zeros((C, C), np.float32), np.zeros((C, C), np.float32)
    for _ in range(1100):
        r = 0.46 * C * math.sqrt(rng.uniform())
        a = rng.uniform(0, 2 * math.pi)
        cx, cy = C / 2 + r * math.cos(a), C / 2 + r * math.sin(a)
        rad = rng.uniform(3.5, 8)
        lit = 0.72 - 0.32 * (r / (0.46 * C)) ** 1.5 + rng.uniform(-0.14, 0.14) - dark

        def inside(dx, dy, rad=rad):
            return dx * dx + dy * dy < rad * rad

        def value(dx, dy, rad=rad, lit=lit):
            # Each clump lit on its upper side.
            return lit + 0.06 * (dy / rad) - 0.05 * (dx * dx + dy * dy) / (rad * rad)

        stamp(val, alpha, cx, cy, rad + 1, inside, value)
    return val, alpha


def bark(rng, cols):
    grain = blob_noise(rng, C, 1)
    for _ in range(10):
        grain = (grain + np.roll(grain, 1, 0) + np.roll(grain, -1, 0)) / 3
    grain /= grain.std()
    v = np.where(grain < -0.9, 0.08, 0.55 + 0.2 * grain)
    return shade(cols, v), np.ones((C, C), np.float32)


def snag_bark(rng):
    """Weathered dead wood: fine grain streaks and long dark cracks along the trunk (v), broad blotches of darker
    weathering, and the band from LIMB_V up darker still for the limbs."""

    def streaks(passes, n):
        g = blob_noise(rng, C, 0)
        for _ in range(n):
            g = (g + np.roll(g, 1, 0) + np.roll(g, -1, 0)) / 3
        for _ in range(passes):
            g = (g + np.roll(g, 1, 1) + np.roll(g, -1, 1)) / 3
        return g / g.std()

    fine, crack = streaks(0, 40), streaks(1, 200)
    v = 0.5 + 0.2 * fine + 0.12 * blob_noise(rng, C, 8)
    v = np.where(crack < -1.5, 0.04, v)
    v[int(LIMB_V * C):] *= 0.8
    return shade(SNAG_BARK, v), np.ones((C, C), np.float32)


def atlas(cells, coloured=None):
    """The 512 atlas from {cell: (rgb or value, alpha)}. A cell's clear texels take its leaves' mean, so its mips keep
    their colour; values quantised to 1/48 so the PNG stays small."""
    img = np.zeros((S, S, 4), np.float32)
    for cell, (v, a) in cells.items():
        rgb = v if v.ndim == 3 else (shade(coloured, v) if coloured else np.repeat(v[..., None], 3, 2))
        rgb = np.round(np.clip(rgb, 0, 1) * 48) / 48
        solid = a > 0.5
        if solid.any():
            rgb = np.where(solid[..., None], rgb, rgb[solid].mean(axis=0))
        x0, y0 = int(cell[0] * S), int(cell[1] * S)
        img[y0:y0 + C, x0:x0 + C, :3] = rgb
        img[y0:y0 + C, x0:x0 + C, 3] = a
    return img


def half(img):
    """The 256 copy: colour averaged over its solid texels, alpha cut at a half."""
    a = img[..., 3:4]
    s = (img[..., :3] * a).reshape(S // 2, 2, S // 2, 2, 3).sum(axis=(1, 3))
    n = a.reshape(S // 2, 2, S // 2, 2, 1).sum(axis=(1, 3))
    m = img[..., :3].reshape(S // 2, 2, S // 2, 2, 3).mean(axis=(1, 3))
    out = np.zeros((S // 2, S // 2, 4), np.float32)
    out[..., :3] = np.where(n > 0, s / np.maximum(n, 1e-6), m)
    out[..., 3] = (n[..., 0] >= 2).astype(np.float32)
    return out


# ---- Geometry ----

class Mesh:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.n = {}

    def vert(self, p, n):
        v = self.bm.verts.new(p)
        self.n[v] = Vector(n).normalized()
        return v

    def face(self, vs, uvs):
        f = self.bm.faces.new(vs)
        for loop, c in zip(f.loops, uvs):
            loop[self.uv].uv = c

    def obj(self, name, mat):
        self.bm.verts.index_update()
        return vb.mesh_object(name, self.bm, [self.n[v] for v in self.bm.verts], mat)


def frame(d):
    a = UP if abs(d.normalized().z) < 0.9 else Vector((1, 0, 0))
    s = d.cross(a).normalized()
    return s, d.cross(s).normalized()


def cell_uv(cell, u, v):
    return cell[0] + 0.004 + 0.492 * u, cell[1] + 0.004 + 0.492 * v


def tube(m, pts, radii, sides, tip=None, vr=(0.0, 1.0)):
    """A bark tube along pts, radius per point, UVs round the bark cell and up it over vr; tip closes it to a point."""
    cell_uv_v = lambda u, t: cell_uv(WOOD, u, vr[0] + (vr[1] - vr[0]) * t)  # noqa: E731
    total = sum((pts[i + 1] - pts[i]).length for i in range(len(pts) - 1)) or 1.0
    rings, s_prev, acc = [], None, 0.0
    for i, (p, r) in enumerate(zip(pts, radii)):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if s_prev is None:
            s, o = frame(d)
        else:
            s = (s_prev - d * s_prev.dot(d)).normalized()
            o = d.cross(s)
        s_prev = s
        if i:
            acc += (pts[i] - pts[i - 1]).length
        rings.append(([m.vert(p + (s * math.cos(2 * math.pi * k / sides) + o * math.sin(2 * math.pi * k / sides)) * r,
                              s * math.cos(2 * math.pi * k / sides) + o * math.sin(2 * math.pi * k / sides))
                       for k in range(sides)], acc / total))
    for (ra, ta), (rb, tb) in zip(rings, rings[1:]):
        for k in range(sides):
            j = (k + 1) % sides
            u0, u1 = k / sides, (k + 1) / sides
            m.face([ra[k], ra[j], rb[j], rb[k]], [cell_uv_v(u0, ta), cell_uv_v(u1, ta), cell_uv_v(u1, tb),
                                                  cell_uv_v(u0, tb)])
    if tip is not None:
        last = rings[-1][0]
        t = m.vert(tip, (tip - pts[-1]).normalized())
        for k in range(sides):
            j = (k + 1) % sides
            m.face([last[k], last[j], t], [cell_uv_v(k / sides, 0.9), cell_uv_v((k + 1) / sides, 0.9),
                                           cell_uv_v((k + 0.5) / sides, 1.0)])


def curve(a, b, lift, n):
    """n points from a to b, bowed up by lift times its length."""
    ln = (b - a).length
    return [a + (b - a) * t + UP * (lift * ln * 4 * t * (1 - t)) for t in np.linspace(0, 1, n)]


class Crown:
    """The crown's ellipsoid: a normal bent out from it, and how deep a point lies in it."""

    def __init__(self, c, rh, rv):
        self.c, self.rh, self.rv = c, rh, rv

    def depth(self, p):
        d = p - self.c
        return math.sqrt((d.x / self.rh) ** 2 + (d.y / self.rh) ** 2 + (d.z / self.rv) ** 2)

    def normal(self, p, own=None, share=0.25):
        d = p - self.c
        g = Vector((d.x / self.rh ** 2, d.y / self.rh ** 2, d.z / self.rv ** 2)).normalized()
        n = g * (1 - share) + UP * 0.12
        if own is not None:
            n += (own if own.dot(g) >= 0 else -own) * share
        return n.normalized()


def card(m, rng, c, nrm, size, cell, crown, nu=3, nv=3, cup=0.14, stretch=1.0):
    """A leaf card: a grid of nu by nv points facing nrm, cupped back at its edges, its UVs one leaf cell turned a
    random quarter and maybe mirrored, its normals bent out from the crown."""
    s, o = frame(nrm)
    a = rng.uniform(0, 2 * math.pi)
    right, up = s * math.cos(a) + o * math.sin(a), -s * math.sin(a) + o * math.cos(a)
    turn, flip = int(rng.integers(4)), rng.uniform() < 0.5
    grid = []
    for j in range(nv):
        row = []
        for i in range(nu):
            x, y = i / (nu - 1) - 0.5, j / (nv - 1) - 0.5
            p = c + right * x * size + up * y * size * stretch - nrm * cup * size * (x * x + y * y)
            u, v = x + 0.5, y + 0.5
            for _ in range(turn):
                u, v = v, 1 - u
            if flip:
                u = 1 - u
            row.append((m.vert(p, crown.normal(p, nrm)), cell_uv(cell, u, v)))
        grid.append(row)
    for j in range(nv - 1):
        for i in range(nu - 1):
            q = (grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i])
            m.face([x[0] for x in q], [x[1] for x in q])


def cap(m, rng, o, r, squash, crown, sides=5, rings=(60.0, 105.0), lump=0.18, share=0.0):
    """A stand-in lobe: an apex and rings on the canopy disc, its normals the crown's, not its own."""
    polar = [math.radians(x) for x in rings]
    turn = rng.uniform(0, 2 * math.pi)

    def vert(th, ph):
        q = r * (1 + lump * rng.uniform(-1, 1) * math.sin(th))
        p = o + Vector((q * math.sin(th) * math.cos(ph), q * math.sin(th) * math.sin(ph), r * squash * math.cos(th)))
        sc = 0.98 * th / polar[-1]
        return m.vert(p, crown.normal(p, (p - o).normalized(), share)), cell_uv(CANOPY, 0.5 + 0.5 * sc * math.cos(ph + turn),
                                                                                0.5 + 0.5 * sc * math.sin(ph + turn))

    apex = vert(0.0, 0.0)
    ring = [[vert(t, 2 * math.pi * k / sides + (0.5 * i * 2 * math.pi / sides)) for k in range(sides)]
            for i, t in enumerate(polar)]
    for k in range(sides):
        a, b = ring[0][k], ring[0][(k + 1) % sides]
        m.face([apex[0], a[0], b[0]], [apex[1], a[1], b[1]])
    for i in range(len(ring) - 1):
        for k in range(sides):
            a, b = ring[i][k], ring[i][(k + 1) % sides]
            c, d = ring[i + 1][k], ring[i + 1][(k + 1) % sides]
            m.face([a[0], c[0], d[0]], [a[1], c[1], d[1]])
            m.face([a[0], d[0], b[0]], [a[1], d[1], b[1]])


# ---- Broadleaves ----

def broadleaf_skeleton(sp, rng):
    cz, rh, rv = sp["crown"]
    crown = Crown(Vector((0, 0, cz)), rh, rv)
    top = cz + 0.25 * rv
    lean = Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0))
    trunk = [Vector((0, 0, 0)) + lean * (t * t) + UP * (top * t) for t in np.linspace(0, 1, 6)]
    n, lo, hi = sp["limbs"]
    turn = rng.uniform(0, 2 * math.pi)
    limbs, lobes = [], [(Vector((0, 0, top + 0.35 * rv)) + lean, sp["lobe"] * rh * 1.05)]
    for i in range(n):
        az = turn + 2 * math.pi * i / n + rng.uniform(-0.35, 0.35)
        z0 = sp["clear"] + (top - sp["clear"]) * 0.75 * (i + rng.uniform(0, 0.8)) / n
        start = Vector((0, 0, z0)) + lean * (z0 / top) ** 2
        rise = math.radians(rng.uniform(lo, hi))
        out = rh * rng.uniform(0.55, 0.68)
        tip = Vector((math.cos(az) * out, math.sin(az) * out, max(z0 + out * math.tan(rise) * 0.6, cz - 0.4 * rv)
                      + rng.uniform(-0.2, 0.4) * rv))
        tip.z = min(tip.z, cz + 0.45 * rv)
        limbs.append((start, tip))
        lobes.append((tip, sp["lobe"] * rh * rng.uniform(0.9, 1.1)))
    return crown, trunk, limbs, lobes


def broadleaf(sp, mat, name, tier, crng):
    """One tier of a broadleaf from its skeleton: hero, mid or far."""
    rng = np.random.default_rng(sp["seed"])
    crown, trunk, limbs, lobes = broadleaf_skeleton(sp, rng)
    m = Mesh()
    r0, r1 = sp["trunk"]
    if tier != "far":
        sides, seg = (8, 6) if tier == "hero" else (5, 3)
        pts = trunk if seg == 6 else trunk[::2] + [trunk[-1]]
        tube(m, pts, [r0 * (1 - t) + r1 * t + (0.12 * r0 if t == 0 else 0) for t in np.linspace(0, 1, len(pts))], sides)
        for a, b in limbs:
            lr = r0 * 0.5
            tube(m, curve(a, b, 0.12, 4 if tier == "hero" else 3), [lr, lr * 0.75, lr * 0.5, lr * 0.3][:4 if tier == "hero" else 3],
                 6 if tier == "hero" else 3)
    total_r = sum(r ** 2 for _, r in lobes)
    if tier == "hero":
        for li, (a, b) in enumerate(limbs):
            centre, lr = lobes[li + 1]
            for _ in range(sp["branches"]):
                t = crng.uniform(0.45, 0.9)
                s = a + (b - a) * t
                d = Vector(tuple(crng.standard_normal(3))).normalized()
                d.z = abs(d.z) * 0.6
                e = centre + d.normalized() * lr * crng.uniform(0.5, 0.85)
                br = r0 * 0.14
                tube(m, curve(s, e, 0.1, 3), [br, br * 0.6, br * 0.25], 4)
    if tier in ("hero", "mid"):
        count, size = sp["clusters"] if tier == "hero" else sp["mid"]
        # Half the cards on the limbs' lobes, half over the whole crown's shell, so the crown reads as one mass
        # with lumps rather than as balls.
        shell = [(crown.c, None)]
        for centre, lr in lobes + shell:
            k = max(3, int(round(count * 0.5 * lr * lr / total_r))) if lr else count // 2
            for _ in range(k):
                d = Vector(tuple(crng.standard_normal(3))).normalized()
                d.z = d.z * 0.8 + 0.25
                d.normalize()
                # Mostly on the outside, where the light is; a few deep in it.
                reach = (crng.uniform(0.6, 1.0) if tier == "mid" else crng.uniform(0.2, 1.0) ** 0.5)
                if lr is None:
                    p = centre + Vector((d.x * crown.rh, d.y * crown.rh, d.z * crown.rv)) * reach * 0.92
                else:
                    p = centre + d * lr * reach
                p.z = max(p.z, crown.c.z - 0.85 * crown.rv)
                own = (d + Vector(tuple(crng.uniform(-0.4, 0.4, 3)))).normalized()
                cell = OUTER if crown.depth(p) > 0.72 or tier == "mid" else INNER
                if tier == "hero":
                    card(m, crng, p, own, size * crng.uniform(0.8, 1.2), cell, crown)
                else:
                    card(m, crng, p, own, size * crng.uniform(0.85, 1.15), cell, crown, nu=3, nv=2, cup=0.1)
    if tier == "far":
        # The top lobe and the four biggest limb lobes, a little larger than the cards reach.
        # One cap over the whole crown and the three biggest limb lobes swelling out of it.
        cap(m, crng, crown.c + UP * 0.15 * crown.rv, crown.rh * 0.98, crown.rv / crown.rh * 0.95, crown, sides=6, lump=0.22)
        for centre, lr in sorted(lobes[1:], key=lambda x: -x[1])[:3]:
            cap(m, crng, centre + UP * 0.1 * lr, lr * 1.2, 0.72, crown)
    return m.obj(name, mat)


# ---- Pine ----

def pine_skeleton(sp, rng):
    """The trunk, crooked a little, and the limbs in loose whorls over the upper part, each with its needle masses
    (centre, radius) along its outer half, the leader's masses on top."""
    h = sp["height"]
    lean = Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))
    kinks = [Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)) * sp["crook"] for _ in range(6)]
    trunk = [lean * t * t + kinks[i] * math.sin(math.pi * t) + UP * (h * t) for i, t in enumerate(np.linspace(0, 1, 6))]

    def axis(z):
        f = z / h * 5
        i = min(int(f), 4)
        return trunk[i] + (trunk[i + 1] - trunk[i]) * (f - i)

    n, whorl = sp["limbs"]
    r, rh = sp["mass"][0], 0.0
    z0, z1 = sp["clear"] * h, 0.86 * h
    limbs, masses = [], []
    turn = rng.uniform(0, 2 * math.pi)
    levels = int(math.ceil(n / whorl))
    k = 0
    for lv in range(levels):
        z = z0 + (z1 - z0) * (lv + rng.uniform(-0.2, 0.25)) / max(levels - 1, 1)
        t = (z - z0) / (z1 - z0)
        for j in range(min(whorl, n - k)):
            az = turn + 2 * math.pi * j / whorl + lv * 1.3 + rng.uniform(-0.6, 0.6)
            rise = math.radians(rng.uniform(*sp["rise"]))
            # Upper limbs nearly as long as the lower ones: the top flattens with age.
            ln = rng.uniform(*sp["len"]) * (1.1 - 0.4 * t)
            a = axis(z)
            d = Vector((math.cos(az) * math.cos(rise), math.sin(az) * math.cos(rise), math.sin(rise)))
            b = a + d * ln + UP * 0.25 * ln
            limbs.append((a, b))
            for f in (0.4, 0.7, 0.98):
                c = a + (b - a) * f + UP * 0.35 * r
                masses.append((c, r * (0.75 + 0.35 * f) * rng.uniform(0.85, 1.15)))
            rh = max(rh, (b - a).length)
            k += 1
    for c in (axis(h) + UP * 0.1, axis(0.93 * h)):
        masses.append((c, r * 1.05))
    crown = Crown(axis((z0 + h) / 2), rh * 0.9, (h - z0) / 2 + r)
    return crown, trunk, axis, limbs, masses


def pine(sp, mat, name, tier, crng):
    rng = np.random.default_rng(sp["seed"])
    crown, trunk, axis, limbs, masses = pine_skeleton(sp, rng)
    m = Mesh()
    r0, r1 = sp["trunk"]
    h = sp["height"]
    if tier == "far":
        # Lumpy caps over the needle masses and one over the crown's middle, so from above it is a ragged top with no
        # trunk showing; the trunk under it is a thin pole from the side.
        z0 = sp["clear"] * h
        tube(m, [trunk[0], axis(z0 + 1.0)], [r0, r0 * 0.7], 3)
        # The body cap reaches from the lowest limbs to the top, so no gap opens between the lumps.
        body = crown.rh * 0.72
        cap(m, crng, crown.c - UP * 0.45 * crown.rv, body, crown.rv * 1.35 / body, crown, sides=6,
            rings=(55.0, 110.0), lump=0.35, share=0.4)
        for c, r in masses[2::3] + masses[-2:-1]:
            cap(m, crng, c, r * 1.25, 0.6, crown, sides=5, rings=(60.0, 100.0), lump=0.35, share=0.55)
        return m.obj(name, mat)
    hero = tier == "hero"
    pts = trunk if hero else [trunk[0], trunk[3], trunk[-1]]
    tube(m, pts, list(np.linspace(r0, r1, len(pts))), 7 if hero else 4)
    for a, b in limbs:
        tube(m, curve(a, b, 0.06, 3 if hero else 2), [r0 * 0.34, r0 * 0.22, r0 * 0.1][:3 if hero else 2], 5 if hero else 3)
        if hero:
            # A side branch to the inner mass, for the open, layered look from below.
            s = a + (b - a) * 0.4
            d = (b - a).normalized().cross(UP).normalized() * crng.choice([-1, 1])
            tube(m, [s, s + (d + (b - a).normalized()).normalized() * 1.1 + UP * 0.2], [r0 * 0.1, r0 * 0.05], 4)
    count, size = (sp["mass"][1], 0.95) if hero else sp["mid"]
    for c, r in masses:
        mass = Crown(c, r, r * 0.62)
        for _ in range(count):
            d = Vector(tuple(crng.standard_normal(3))).normalized()
            d.z = d.z * 0.7 + 0.2
            d.normalize()
            reach = crng.uniform(0.35, 1.0) ** 0.6
            p = c + Vector((d.x * r, d.y * r, d.z * r * 0.62)) * reach
            # Masses droop: the cards hang a little off the up-facing.
            own = (d + Vector(tuple(crng.uniform(-0.5, 0.5, 3))) - UP * 0.2).normalized()
            cell = INNER if (hero and (reach < 0.6 or d.z < -0.1)) else OUTER
            sz = size * r * crng.uniform(0.8, 1.2)
            card(m, crng, p, own, sz, cell, mass, nu=2, nv=2, cup=0.0)
    return m.obj(name, mat)


# ---- Hemlock ----

def hemlock(sp, mat, name, tier, crng):
    h, base = sp["height"], sp["base"]
    rng = np.random.default_rng(sp["seed"])
    lean = Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), 0))
    axis = lambda z: lean * (z / h) ** 2 + UP * z  # noqa: E731
    crown = Crown(Vector((0, 0, h * 0.45)), base, h * 0.55)
    m = Mesh()
    if tier == "far":
        # A soft pyramid of four stacked tiers, each flaring out past the one above so its edge is ragged; the
        # normals lean out from each tier, so the lit side reads lighter than the shaded one.
        for z, r, ht in ((sp["z0"], base * 1.05, h * 0.34), (h * 0.26, base * 0.82, h * 0.3), (h * 0.46, base * 0.58, h * 0.3),
                         (h * 0.66, base * 0.34, h * 0.34)):
            cap(m, crng, axis(z), r, ht / r, crown, sides=7, rings=(50.0, 96.0), lump=0.3, share=0.6)
        return m.obj(name, mat)
    r0, r1 = sp["trunk"]
    tube(m, [axis(z) for z in np.linspace(0, h, 5 if tier == "hero" else 3)],
         list(np.linspace(r0, r1, 5 if tier == "hero" else 3)), 6 if tier == "hero" else 4)
    if tier == "hero":
        step, per, nv, wmul = sp["step"], sp["per"], 4, 1.0
    else:
        step, per, wmul = sp["mid"][0], sp["mid"][1], sp["mid"][2]
        nv = 3
    turn = rng.uniform(0, 2 * math.pi)
    z = sp["z0"]
    i = 0
    while z < h - 0.6:
        t = (z - sp["z0"]) / (h - sp["z0"])
        ln = base * (1 - t) ** 0.9 + 0.5
        for k in range(per):
            az = turn + 2 * math.pi * k / per + i * 2.4 + crng.uniform(-0.3, 0.3)
            d = Vector((math.cos(az), math.sin(az), 0.12))
            # Tilted up across its width, so a spray shows from the side as well as from above.
            side = (d.cross(UP).normalized() * 0.8 + UP * 0.45).normalized()
            w = sp["width"] * wmul * (0.75 + 0.5 * (1 - t))
            start = axis(z)
            rows = []
            for j in range(nv):
                s = j / (nv - 1)
                p = start + d * ln * s - UP * sp["droop"] * ln * s * s
                ww = w * (0.35 + 0.65 * s)
                rows.append([(m.vert(p + side * ww * x, crown.normal(p + side * ww * x, UP + d * 0.4, 0.3)),
                              cell_uv(OUTER if (s > 0.4 or tier == "mid") else INNER, x + 0.5, s)) for x in (-0.5, 0.5)])
            for j in range(nv - 1):
                q = (rows[j][0], rows[j][1], rows[j + 1][1], rows[j + 1][0])
                m.face([x[0] for x in q], [x[1] for x in q])
        z += step * (0.85 + 0.3 * crng.uniform())
        i += 1
    # The nodding leader.
    tip = axis(h) + Vector((0.5, 0, -0.2))
    side = Vector((0, 1, 0))
    q = [axis(h - 1.4) - side * 0.35, axis(h - 1.4) + side * 0.35, tip + side * 0.15, tip - side * 0.15]
    m.face([m.vert(p, crown.normal(p)) for p in q],
           [cell_uv(OUTER, 0, 0), cell_uv(OUTER, 1, 0), cell_uv(OUTER, 1, 1), cell_uv(OUTER, 0, 1)])
    return m.obj(name, mat)


# ---- The chestnut snag ----

def snag(sp, mat, name, tier, crng):
    rng = np.random.default_rng(sp["seed"])
    h = sp["height"]
    lean = Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))
    axis = lambda z: lean * (z / h) ** 2 + UP * z  # noqa: E731
    r0, r1 = sp["trunk"]
    m = Mesh()
    n = {"hero": 8, "mid": 5, "far": 3}[tier]
    rings = {"hero": 7, "mid": 3, "far": 2}[tier]
    zs = list(np.linspace(0, h, rings))
    # Bark plates: the radius steps in and out up the trunk; a flared foot.
    radii = [r0 * (1 - t) + r1 * t + (0.25 * r0 if t == 0 else 0) + (0.03 * rng.uniform(-1, 1) if tier == "hero" else 0)
             for t in np.linspace(0, 1, rings)]
    limb_v = (LIMB_V + 0.02, 1.0)
    tube(m, [axis(z) for z in zs], radii, n, vr=(0.0, LIMB_V - 0.02))
    if tier != "far":
        # The split top: two jagged spikes off the broken trunk.
        for k, ln in enumerate(sp["spikes"]):
            off = Vector((math.cos(k * 2.6 + 0.4), math.sin(k * 2.6 + 0.4), 0)) * r1 * 0.45
            a = axis(h) + off
            tube(m, [a - UP * 0.4, a], [r1 * 0.5, r1 * 0.42], 4 if tier == "hero" else 3, tip=a + UP * ln + off * 0.8,
                 vr=limb_v)
    for i, (z, ln, rise) in enumerate(sp["limbs"]):
        if tier == "far" and i % 2:
            continue
        az = rng.uniform(0, 2 * math.pi)
        d = Vector((math.cos(az) * math.cos(math.radians(rise)), math.sin(az) * math.cos(math.radians(rise)), math.sin(math.radians(rise))))
        a = axis(z)
        b = a + d * ln
        lr = r1 * 0.55
        if tier == "hero":
            tube(m, curve(a, b, 0.06, 3), [lr, lr * 0.8, lr * 0.6], 5, vr=limb_v)
            if ln > 2.5:
                e = b + (d + Vector(tuple(rng.uniform(-0.6, 0.6, 3)))).normalized() * 1.1
                tube(m, [b, e], [lr * 0.55, lr * 0.3], 4, vr=limb_v)
        else:
            tube(m, [a, b], [lr, lr * 0.6], 3, vr=limb_v)
    return m.obj(name, mat)


# ---- Main ----

def main():
    args = vb.parse_args([FOLDER])
    vb.reset_scene()
    built, atlases = [], {}

    def materials(key, img):
        hi = vb.atlas_material(key + "_hero", vb.make_image(key + "_atlas", img))
        lo = vb.atlas_material(key, vb.make_image(key + "_atlas_256", half(img)))
        atlases[key] = img
        return hi, lo

    def tiers(species, shapes, builder, specs):
        rng = np.random.default_rng(specs[shapes[0]]["seed"] + 1000)
        hi, lo = mats[species]
        for sname in shapes:
            sp = specs[sname]
            built.append((species, "hero", builder(sp, hi, sname + "_hero", "hero", np.random.default_rng(sp["seed"] + 1))))
            built.append((species, "mid", builder(sp, lo, sname, "mid", np.random.default_rng(sp["seed"] + 2))))
        built.append((species, "far", builder(specs[shapes[0]], lo, species + "_far", "far", rng)))

    mats = {}
    for species in ("oak", "maple", "hickory", "poplar"):
        rng = np.random.default_rng(SHAPES[species]["seed"] + 500)
        o = leaf_spray(rng, LEAF[species])
        i = leaf_spray(rng, LEAF[species])
        img = atlas({OUTER: o, INNER: (i[0] * 0.62, i[1]), CANOPY: canopy_disc(rng, 0.0), WOOD: bark(rng, SHAPES[species]["bark"])})
        mats[species] = materials(species, img)
        tiers(species, [n for n in SHAPES if n.rstrip("2") == species], broadleaf, SHAPES)

    rng = np.random.default_rng(PINE["pine"]["seed"] + 500)
    o, i = needle_spray(rng, False), needle_spray(rng, True)
    disc = canopy_disc(rng, 0.0)
    cells = {OUTER: o, INNER: (i[0] * 0.7, i[1]), CANOPY: (shade(PINE_FAR, disc[0]), disc[1]), WOOD: bark(rng, PINE_BARK)}
    mats["pine"] = materials("pine", atlas(cells))
    tiers("pine", ["pine", "pine2"], pine, PINE)

    rng = np.random.default_rng(HEMLOCK["seed"] + 500)
    o, i = hemlock_spray(rng), hemlock_spray(rng, 0.62)
    disc = canopy_disc(rng, 0.0)
    cells = {OUTER: o, INNER: (i[0] * 0.75, i[1]), CANOPY: (shade(HEMLOCK_FAR, disc[0]), disc[1]),
             WOOD: bark(rng, HEMLOCK_BARK)}
    mats["hemlock"] = materials("hemlock", atlas(cells))
    tiers("hemlock", ["hemlock"], hemlock, {"hemlock": HEMLOCK})

    rng = np.random.default_rng(SNAGS["chestnut"]["seed"] + 500)
    mats["chestnut"] = materials("chestnut", atlas({WOOD: snag_bark(rng)}))
    tiers("chestnut", ["chestnut", "chestnut2"], snag, SNAGS)

    folder = os.path.join(args.out, args.chapter)
    os.makedirs(folder, exist_ok=True)
    for f in os.listdir(folder):
        if f.endswith(".glb.bin"):
            os.remove(os.path.join(folder, f))
    models = {}
    for species, tier, obj in built:
        glb = vb.export_glb(obj, args.out, args.chapter, obj.name)
        vb.report(obj, glb, [])
        d = obj.dimensions
        models[obj.name] = {"species": species, "tier": tier, "triangles": vb.triangles(obj),
                            "texture_px": S if tier == "hero" else S // 2, "width_m": round(max(d.x, d.y), 2),
                            "height_m": round(d.z, 2)}

    palette = {s: [(n, tint_of(c), w) for n, c, w in stops] for s, stops in PALETTE.items()}
    palette.update(TINTS)
    share = {}
    for s, stops in palette.items():
        for n, _, w in stops:
            share[CLASS[n]] = share.get(CLASS[n], 0) + MIX[s][0] * w
    print("VEG crown classes: " + ", ".join("%s %.1f %%" % (k, 100 * v) for k, v in sorted(share.items(), key=lambda x: -x[1])))
    out = {
        "wood_uv": list(WOOD_UV),
        "hero_m": HERO_M,
        "classes": {k: round(v, 4) for k, v in share.items()},
        "notes": NOTES,
        "species": [{
            "name": s, "share": MIX[s][0], "where": MIX[s][1],
            # Index i of hero is the same shape as index i of mid, so a tree keeps its shape across the switch.
            "mid": (mids := sorted(n for n, m in models.items() if m["species"] == s and m["tier"] == "mid")),
            "hero": [n + "_hero" for n in mids],
            "far": s + "_far",
            "tints": [{"name": n, "class": CLASS[n], "srgb": list(c), "weight": w} for n, c, w in palette[s]],
        } for s in MIX],
        "models": models,
    }
    path = os.path.join(folder, "palette.json")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(out, indent=2) + "\n")
    print("VEG palette", path)
    if args.render:
        os.makedirs(args.render, exist_ok=True)
        for s, img in atlases.items():
            vb.write_png(os.path.join(args.render, "%s_%s_atlas.png" % (FOLDER, s)),
                         np.round(np.clip(img[::-1], 0, 1) * 255).astype(np.uint8))


# yardtree.py imports this file for its builders.
if __name__ == "__main__":
    main()
