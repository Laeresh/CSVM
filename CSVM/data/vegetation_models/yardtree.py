"""Generates the yard trees of a dry 1930s Los Angeles suburb, for the tree cells of C2's Enhanced
block floor (CSVM/data/city_models/c2_ground.py). No card exists for them: the original paints its
trees into the ground. The species, each open-grown (a short trunk, a low wide crown):

- yardtree_broad, a California pepper tree: a light olive crown of fine leaflets, weeping at its rim.
- yardtree_oak, a coast live oak: a dense, dark, wide crown on low spreading limbs.
- yardtree_mid, an elm or jacaranda: a taller, open, feathery crown in a dusty mid green.
- yardtree_gum, a eucalyptus: tall and sparse, pale grey-green hanging leaves on a pale trunk.
- yardtree_citrus, an orchard's orange tree: a small dense dark ball on a short trunk, in fruit.
- yardtree_cypress, an Italian cypress: a dark column.

A near model is the Appalachian forest's hero build (appalachiatree.py: a curving trunk, limbs, a
crown of cupped alpha-tested leaf-cluster cards whose normals lean out of the crown) on this file's
species, shapes and atlases. A card here is a 3 by 2 grid, so a yard crown takes the hero's card
density at a third of its triangles. A weeping species adds hanging strand cards. A species may hold
several shapes (<name>, <name>2) on one atlas, which CityDressing picks between per tree. The colour
is in the texture, and CityDressing tints each tree a little by its instance colour.

Each is built at a reference crown diameter (SPECS' "crown"), and CityDressing scales it to the
crown box of the floor's tree cell, so the species stand in every size the layout holds.

A far twin (<name>_far) is the flat canopy: one square lying FLAT_Z over the ground whose texture is
the first shape's crown painted from above, each leaf card a clump lit by its height, so the near
model and its twin agree in outline and colour. Its corner normals lean outward, so the sun term
shades it across like a dome. The dressing hands the near model over to it with distance.

Atlas cells (Blender UV, v up): outer leaves (0, 0), inner leaves (0.5, 0), hanging strands (0, 0.5),
bark (0.5, 0.5).

  .\\scripts\\MakeVegetationModel.ps1 -Species yardtree -NoRender

Usage and conventions: veg_blender.py.
"""

import math
import os
import sys

# No __pycache__ beside the shipped models.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

import appalachiatree as ap  # noqa: E402
import veg_blender as vb  # noqa: E402

# TUNE. The flat canopy's height over the ground, clear of the floor's depth at range.
FLAT_Z = 0.3
STRANDS = ap.CANOPY
ORANGE = (0.80, 0.42, 0.08)
# TUNE. The lit leaves' value over appalachiatree's, whose crowns take their light from a tint.
LIFT = 0.14

# TUNE in game. Per species: the reference crown diameter, the leaf (appalachiatree's LEAF form), the
# leaf colours and bark (dark, body, light, sRGB), the atlas edge, and its shapes. A shape is
# appalachiatree's SHAPES form with cards (count, edge in metres), shell (the share of cards on the
# whole crown and not on a limb's lobe) and droop (hanging strand cards: count, width, drop).
SPECS = {
    "yardtree_broad": {
        "crown": 7.4, "px": 512,
        "leaf": {"len": 10.0, "aspect": 0.3, "kind": "ellipse", "n": 2600},
        "colours": ((0.085, 0.120, 0.060), (0.230, 0.290, 0.150), (0.420, 0.480, 0.270)),
        "bark": ((0.13, 0.11, 0.09), (0.30, 0.26, 0.21), (0.44, 0.39, 0.32)),
        "shapes": [
            {"seed": 71, "trunk": (0.32, 0.15), "crown": (4.3, 3.1, 1.9), "clear": 1.7, "limbs": (4, 22, 48),
             "lobe": 0.5, "cards": (120, 1.35), "shell": 0.5, "droop": (40, 1.5, 2.2)},
            {"seed": 72, "trunk": (0.30, 0.15), "crown": (4.0, 3.2, 1.7), "clear": 1.5, "limbs": (5, 15, 40),
             "lobe": 0.48, "cards": (116, 1.35), "shell": 0.5, "droop": (44, 1.5, 2.0)},
        ],
    },
    "yardtree_oak": {
        "crown": 7.4, "px": 512,
        "leaf": {"len": 11.0, "aspect": 0.55, "kind": "ellipse", "n": 1500},
        "colours": ((0.050, 0.080, 0.050), (0.150, 0.200, 0.120), (0.300, 0.360, 0.220)),
        "bark": ((0.09, 0.08, 0.07), (0.21, 0.19, 0.17), (0.33, 0.31, 0.28)),
        "shapes": [
            {"seed": 75, "trunk": (0.38, 0.20), "crown": (3.7, 3.25, 1.9), "clear": 1.3, "limbs": (5, 10, 34),
             "lobe": 0.52, "cards": (130, 1.45), "shell": 0.5},
            {"seed": 76, "trunk": (0.36, 0.20), "crown": (4.0, 3.2, 2.1), "clear": 1.5, "limbs": (4, 14, 38),
             "lobe": 0.55, "cards": (124, 1.45), "shell": 0.5},
        ],
    },
    "yardtree_mid": {
        "crown": 5.6, "px": 512,
        "leaf": {"len": 14.0, "aspect": 0.45, "kind": "ellipse", "n": 1000},
        "colours": ((0.070, 0.110, 0.050), (0.180, 0.250, 0.115), (0.350, 0.420, 0.215)),
        "bark": ((0.12, 0.11, 0.09), (0.27, 0.25, 0.21), (0.42, 0.40, 0.35)),
        "shapes": [
            {"seed": 73, "trunk": (0.22, 0.10), "crown": (4.1, 2.35, 2.2), "clear": 1.7, "limbs": (4, 42, 64),
             "lobe": 0.52, "cards": (90, 1.3), "shell": 0.5},
            {"seed": 74, "trunk": (0.21, 0.10), "crown": (3.7, 2.4, 1.8), "clear": 1.5, "limbs": (4, 30, 52),
             "lobe": 0.5, "cards": (78, 1.3), "shell": 0.45},
        ],
    },
    "yardtree_gum": {
        "crown": 5.0, "px": 512,
        "leaf": {"len": 22.0, "aspect": 0.2, "kind": "ellipse", "n": 620},
        "colours": ((0.110, 0.150, 0.115), (0.270, 0.330, 0.265), (0.470, 0.530, 0.430)),
        "bark": ((0.30, 0.26, 0.21), (0.55, 0.51, 0.44), (0.72, 0.69, 0.62)),
        "shapes": [
            {"seed": 77, "trunk": (0.27, 0.09), "crown": (9.2, 2.0, 3.6), "clear": 4.6, "limbs": (4, 48, 70),
             "lobe": 0.5, "cards": (64, 1.45), "shell": 0.4, "droop": (26, 1.3, 1.9)},
        ],
    },
    "yardtree_citrus": {
        "crown": 3.0, "px": 256, "fruit": 26,
        "leaf": {"len": 15.0, "aspect": 0.45, "kind": "ellipse", "n": 1000},
        "colours": ((0.035, 0.075, 0.030), (0.100, 0.190, 0.070), (0.230, 0.350, 0.140)),
        "bark": ((0.11, 0.10, 0.08), (0.25, 0.23, 0.19), (0.38, 0.35, 0.29)),
        "shapes": [
            {"seed": 79, "trunk": (0.11, 0.07), "crown": (1.75, 1.22, 1.15), "clear": 0.45, "limbs": (3, 30, 55),
             "lobe": 0.6, "cards": (44, 0.95), "shell": 0.75},
        ],
    },
    "yardtree_cypress": {
        "crown": 1.7, "px": 256,
        "leaf": {"len": 9.0, "aspect": 0.35, "kind": "ellipse", "n": 3000},
        "colours": ((0.025, 0.050, 0.035), (0.070, 0.120, 0.070), (0.150, 0.220, 0.125)),
        "bark": ((0.11, 0.09, 0.07), (0.24, 0.21, 0.18), (0.36, 0.32, 0.27)),
        "shapes": [
            {"seed": 83, "trunk": (0.12, 0.05), "crown": (3.25, 0.62, 3.15), "clear": 0.3, "limbs": (0, 0, 0),
             "lobe": 0.6, "cards": (46, 0.95), "shell": 1.0},
        ],
    },
}


def strand_spray(rng, leaf):
    """Hanging strands on a 256 cell: threads of small leaflets falling from the cell's top edge to
    their own lengths, so a card of it hangs from a crown's rim as a weeping tree's twigs do."""
    c = ap.C
    val, alpha = np.zeros((c, c), np.float32), np.zeros((c, c), np.float32)
    ln, asp = leaf["len"], leaf["aspect"]
    for _ in range(30):
        x = rng.uniform(0.06, 0.94) * c
        drop = rng.uniform(0.45, 0.97) * c
        sway, phase, base = rng.uniform(2, 7), rng.uniform(0, 6.28), rng.uniform(0.34, 0.7)
        for k, y in enumerate(np.arange(c - 2.0, c - drop, -0.42 * ln)):
            side = 1 if k % 2 else -1
            cx = x + sway * math.sin(phase + (c - y) / 40) + side * 0.3 * ln
            # A leaflet points down and out from its thread.
            th = -math.pi / 2 + side * 0.75
            ca, sa = math.cos(th), math.sin(th)

            def inside(dx, dy, ca=ca, sa=sa):
                u, w = (dx * ca + dy * sa) / ln, (-dx * sa + dy * ca) / ln
                return np.abs(w) < 0.5 * max(asp, 0.3) * np.sqrt(np.clip(1 - (2 * u) ** 2, 0, 1))

            ap.stamp(val, alpha, cx, y, ln * 0.7, inside, lambda dx, dy, b=base: b + 0.0015 * dy)
    return val, alpha


def leaf_spray(rng, leaf):
    """appalachiatree's leaf cluster with its middle filled: fine leaves leave its heart thin, and a
    card that is clear at its middle is cut away whole at range. A half-size, darker cluster lies under it."""
    val, alpha = ap.leaf_spray(rng, leaf)
    under, cover = ap.leaf_spray(rng, leaf)
    q = ap.C // 4
    heart = (slice(q, 3 * q), slice(q, 3 * q))
    clear = alpha[heart] < 0.5
    val[heart] = np.where(clear, under[::2, ::2] * 0.8, val[heart])
    alpha[heart] = np.where(clear, cover[::2, ::2], alpha[heart])
    # A lobed outline, so a card reads as a sprig and not as a disc.
    yy, xx = np.mgrid[0:ap.C, 0:ap.C] - ap.C / 2 + 0.5
    ang = np.arctan2(yy, xx)
    rim = 0.45 * ap.C * (0.78 + 0.13 * np.sin(3 * ang + rng.uniform(0, 6.28)) + 0.09 * np.sin(5 * ang + rng.uniform(0, 6.28)))
    return val, np.where(np.hypot(xx, yy) < rim, alpha, 0.0).astype(np.float32)


def coloured(cols, cell, fruit=0, rng=None):
    """A value cell in the species' colours, with fruit scattered over its leaves."""
    val, alpha = cell
    rgb = ap.shade(cols, val)
    for _ in range(fruit):
        r = 0.36 * ap.C * math.sqrt(rng.uniform())
        a = rng.uniform(0, 2 * math.pi)
        yy, xx = np.mgrid[0:ap.C, 0:ap.C]
        d = np.hypot(xx - ap.C / 2 - r * math.cos(a), yy - ap.C / 2 - r * math.sin(a))
        rgb = np.where((d < 5.5)[..., None], np.array(ORANGE, np.float32) * (1.1 - 0.3 * (d / 5.5)[..., None]), rgb)
        alpha = np.where(d < 5.5, 1.0, alpha)
    return rgb.astype(np.float32), alpha


def draw_atlas(spec, rng):
    cols = spec["colours"]
    outer, inner = leaf_spray(rng, spec["leaf"]), leaf_spray(rng, spec["leaf"])
    cells = {ap.OUTER: coloured(cols, (outer[0] + LIFT, outer[1]), spec.get("fruit", 0), rng),
             ap.INNER: coloured(cols, (inner[0] * 0.66, inner[1])),
             ap.WOOD: ap.bark(rng, spec["bark"])}
    if any("droop" in s for s in spec["shapes"]):
        cells[STRANDS] = coloured(cols, strand_spray(rng, spec["leaf"]))
    img = ap.atlas(cells)
    return img if spec["px"] == ap.S else ap.half(img)


def build_near(sp, mat, name):
    """One shape: the hero build's trunk, limbs and leaf cards, and its hanging strands. Returns the
    object and its cards as (centre, edge, lit), which the flat canopy is painted from."""
    rng = np.random.default_rng(sp["seed"])
    crown, trunk, limbs, lobes = ap.broadleaf_skeleton(sp, rng)
    m = ap.Mesh()
    r0, r1 = sp["trunk"]
    pts = trunk[::2] + [trunk[-1]]
    ap.tube(m, pts, [r0 * (1 - t) + r1 * t + (0.15 * r0 if t == 0 else 0) for t in np.linspace(0, 1, len(pts))], 6)
    for a, b in limbs:
        lr = r0 * 0.5
        ap.tube(m, ap.curve(a, b, 0.12, 3), [lr, lr * 0.7, lr * 0.35], 4)
    cards = []
    count, size = sp["cards"]
    total_r = sum(r ** 2 for _, r in lobes)
    for centre, lr in lobes + [(crown.c, None)]:
        k = int(round(count * sp["shell"])) if lr is None else int(round(count * (1 - sp["shell"]) * lr * lr / total_r))
        for _ in range(k):
            d = Vector(tuple(rng.standard_normal(3))).normalized()
            d.z = d.z * 0.8 + 0.25
            d.normalize()
            # Mostly on the outside, where the light is; a few deep in it.
            reach = rng.uniform(0.2, 1.0) ** 0.5
            if lr is None:
                p = centre + Vector((d.x * crown.rh, d.y * crown.rh, d.z * crown.rv)) * reach * 0.92
            else:
                p = centre + d * lr * reach
            p.z = max(p.z, crown.c.z - 0.85 * crown.rv)
            own = (d + Vector(tuple(rng.uniform(-0.4, 0.4, 3)))).normalized()
            # The underside is shade, as the heart is.
            lit = crown.depth(p) > 0.72 and p.z > crown.c.z - 0.45 * crown.rv
            edge = size * rng.uniform(0.8, 1.2)
            ap.card(m, rng, p, own, edge, ap.OUTER if lit else ap.INNER, crown, nu=3, nv=2, cup=0.12)
            cards.append((p, edge, lit))
    n, w, drop = sp.get("droop", (0, 0, 0))
    for _ in range(n):
        az = rng.uniform(0, 2 * math.pi)
        out = Vector((math.cos(az), math.sin(az), 0))
        top = crown.c + out * crown.rh * rng.uniform(0.55, 1.0) + ap.UP * crown.rv * rng.uniform(-0.5, 0.1)
        face = (out + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))).normalized()
        right = face.cross(ap.UP).normalized() * (w * rng.uniform(0.8, 1.2) / 2)
        fall = ap.UP * -min(drop * rng.uniform(0.7, 1.2), top.z - 1.2) + face * rng.uniform(-0.15, 0.25)
        corners = ((top - right, (0, 1)), (top + right, (1, 1)), (top + right + fall, (1, 0)), (top - right + fall, (0, 0)))
        flip = rng.uniform() < 0.5
        m.face([m.vert(p, crown.normal(p, face)) for p, _ in corners],
               [ap.cell_uv(STRANDS, 1 - u if flip else u, v) for _, (u, v) in corners])
        cards.append((top, w * 0.8, True))
    return m.obj(name, mat), cards


def draw_flat(spec, cards, half, rng):
    """The crown seen from above, on a square of 2 * half metres: each card a ragged clump, the higher
    over the lower and lighter, in the species' colours, and clear where no card lies."""
    c = ap.C
    val, alpha = np.zeros((c, c), np.float32), np.zeros((c, c), np.float32)
    zs = [p.z for p, _, _ in cards]
    lo, span = min(zs), max(max(zs) - min(zs), 0.1)
    for p, edge, lit in sorted(cards, key=lambda x: x[0].z):
        rad = 0.4 * edge / (2 * half) * c
        light = 0.3 + 0.5 * (p.z - lo) / span + rng.uniform(-0.08, 0.08) - (0.0 if lit else 0.1)
        lobes, phase = int(rng.integers(7, 13)), rng.uniform(0, 6.28)

        def inside(dx, dy, rad=rad, lobes=lobes, phase=phase):
            return np.hypot(dx, dy) < rad * (1 + 0.14 * np.sin(lobes * np.arctan2(dy, dx) + phase))

        def value(dx, dy, rad=rad, light=light):
            return light + 0.05 * (dy / rad) - 0.07 * (dx * dx + dy * dy) / (rad * rad)

        ap.stamp(val, alpha, (p.x / half + 1) / 2 * c, (p.y / half + 1) / 2 * c, rad * 1.3 + 1, inside, value)
    grain = rng.uniform(-1, 1, (c, c)).astype(np.float32)
    val += 0.12 * (grain + np.roll(grain, 1, 0) + np.roll(grain, 1, 1)) / 3
    img = np.zeros((c, c, 4), np.float32)
    # Clear texels carry the body colour, so a mip level's edges do not darken.
    img[..., :3] = np.where(alpha[..., None] > 0.5, ap.shade(spec["colours"], val), np.array(spec["colours"][1], np.float32))
    img[..., 3] = alpha
    return img


def build_flat(half, mat, name):
    """The flat canopy: one square of 2 * half metres, its corner normals leaning outward."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    h = half
    corners = ((-h, -h), (h, -h), (h, h), (-h, h))
    verts = [bm.verts.new((x, y, FLAT_Z)) for x, y in corners]
    f = bm.faces.new(verts)
    for loop, (x, y) in zip(f.loops, corners):
        loop[uv].uv = ((x / h + 1) / 2, (y / h + 1) / 2)
    bm.verts.index_update()
    normals = [(0.55 * x / h, 0.55 * y / h, 0.63) for x, y in corners]
    return vb.mesh_object(name, bm, normals, mat)


def main():
    args = vb.parse_args(["C2"])
    vb.reset_scene()
    for name, spec in SPECS.items():
        rng = np.random.default_rng(spec["shapes"][0]["seed"] + 500)
        img = draw_atlas(spec, rng)
        mat = vb.atlas_material(name, vb.make_image(name + "_atlas", img))
        built = [build_near(sp, mat, name + (str(i + 1) if i else "")) for i, sp in enumerate(spec["shapes"])]
        near, cards = built[0]
        half = math.ceil(max(near.dimensions.x, near.dimensions.y) * 5 + 1) / 10
        flat = draw_flat(spec, cards, half, rng)
        far = build_flat(half, vb.atlas_material(name + "_far", vb.make_image(name + "_flat", flat)), name + "_far")
        for obj in [o for o, _ in built] + [far]:
            vb.report(obj, vb.export_glb(obj, args.out, args.chapter, obj.name), [])
        print("VEG %s: reference crown %.1f m, flat canopy %.1f m" % (name, spec["crown"], 2 * half))
        if args.render:
            os.makedirs(args.render, exist_ok=True)
            for stem, pic in ((name + "_atlas", img), (name + "_flat", flat)):
                vb.write_png(os.path.join(args.render, "C2_%s.png" % stem), np.round(np.clip(pic[::-1], 0, 1) * 255).astype(np.uint8))


if __name__ == "__main__":
    main()
