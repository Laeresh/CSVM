"""Generates the yard trees of a dry 1930s Los Angeles suburb, for the tree cells of C2's Enhanced
block floor (CSVM/data/city_models/c2_ground.py): yardtree_broad (a pepper tree or live oak, a low
spreading crown in grey olive), yardtree_mid (an elm or jacaranda, a taller crown in a dusty mid
green), yardtree_citrus (an orchard's orange tree, a dense dark ball on a short trunk) and
yardtree_cypress (an Italian cypress, a dark spindle), each with a _far twin. No card exists for
them: the original paints its trees into the ground.

A near model is citytree's builder (a trunk, limbs, a crown of domes) on its own atlas. Each is
built at a reference crown diameter (SPEC's "crown"), and CityDressing scales it to the crown box of
the floor's tree cell, so the species stand in every size the layout holds.

A far twin is the flat canopy the floor leaves unpainted: one square of the crown's diameter lying
FLAT_Z over the ground, on a texture of its own that holds the crown seen from above (the same domes'
discs, lit at their middles, cut to their ragged outline by the alpha). Its corner normals lean
outward, so the sun term shades it across like a dome. The dressing hands the near model over to it
with distance.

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

import citytree as ct  # noqa: E402
import veg_blender as vb  # noqa: E402

# TUNE. The flat canopy's height over the ground, clear of the floor's depth at range.
FLAT_Z = 0.3
FLAT_PX = 128

# TUNE in game. Per species: citytree's numbers, the crown diameter the model is built at, and the
# flat canopy's domes as (out, radius) in crown radii, the first at the middle and the rest on a ring.
SPECS = {
    "yardtree_broad": {
        **ct.SPEC,
        "seed": 71,
        "crown": 7.4,
        "colours": ((0.115, 0.150, 0.085), (0.225, 0.275, 0.150), (0.400, 0.440, 0.260)),
        "bark": ((0.34, 0.30, 0.25), (0.46, 0.41, 0.34), (0.22, 0.18, 0.15)),
        "trunk": {"r": (0.30, 0.20), "clear": 1.9, "top": 3.9, "sides": 5},
        "limbs": {"count": 3, "r": 0.13, "sides": 3},
        "top": {"r": 2.5, "z": 4.6, "squash": 0.62},
        "ring": {"count": 5, "out": (1.8, 2.2), "r": (1.7, 2.0), "z": (3.5, 4.1), "squash": 0.68},
        "lumps": 0.3,
        "flat": ((0.0, 0.62), (0.52, 0.47)),
    },
    "yardtree_mid": {
        **ct.SPEC,
        "seed": 73,
        "crown": 5.6,
        "colours": ((0.090, 0.135, 0.065), (0.185, 0.255, 0.120), (0.350, 0.420, 0.215)),
        "bark": ((0.33, 0.31, 0.27), (0.44, 0.42, 0.37), (0.21, 0.19, 0.16)),
        "trunk": {"r": (0.20, 0.14), "clear": 2.4, "top": 4.8, "sides": 5},
        "limbs": {"count": 2, "r": 0.09, "sides": 3},
        "top": {"r": 1.9, "z": 5.6, "squash": 0.9},
        "ring": {"count": 4, "out": (1.2, 1.5), "r": (1.4, 1.6), "z": (4.2, 4.9), "squash": 0.8},
        "flat": ((0.0, 0.64), (0.48, 0.5)),
    },
    "yardtree_citrus": {
        **ct.SPEC,
        "seed": 79,
        "crown": 3.0,
        "colours": ((0.050, 0.095, 0.040), (0.100, 0.180, 0.070), (0.215, 0.320, 0.130)),
        "bark": ((0.30, 0.27, 0.22), (0.38, 0.35, 0.29), (0.20, 0.17, 0.14)),
        "trunk": {"r": (0.11, 0.09), "clear": 0.5, "top": 1.5, "sides": 4},
        "limbs": {"count": 0, "r": 0.05, "sides": 3},
        "top": {"r": 1.35, "z": 1.95, "squash": 0.95},
        "ring": {"count": 3, "out": (0.55, 0.7), "r": (1.0, 1.1), "z": (1.5, 1.7), "squash": 0.9},
        "rings": (60.0, 115.0),
        "lumps": 0.18,
        "flat": ((0.0, 0.8), (0.4, 0.58)),
    },
    "yardtree_cypress": {
        **ct.SPEC,
        "seed": 83,
        "crown": 1.7,
        "colours": ((0.040, 0.075, 0.045), (0.080, 0.135, 0.075), (0.165, 0.235, 0.130)),
        "bark": ((0.30, 0.26, 0.22), (0.38, 0.33, 0.28), (0.20, 0.17, 0.14)),
        "trunk": {"r": (0.12, 0.08), "clear": 0.3, "top": 2.0, "sides": 3},
        "limbs": {"count": 0, "r": 0.05, "sides": 3},
        "top": {"r": 0.9, "z": 4.1, "squash": 4.0},
        "ring": {"count": 0, "out": (0.0, 0.0), "r": (0.0, 0.0), "z": (0.0, 0.0), "squash": 1.0},
        "rings": (30.0, 60.0, 90.0, 120.0, 150.0),
        "lumps": 0.12,
        "flat": ((0.0, 0.95),),
    },
}


def draw_flat(spec, rng):
    """The crown seen from above, (FLAT_PX, FLAT_PX, 4): each dome a disc lit at its middle and dark at
    its rim, as citytree's disc cells are, the nearest dome's light at every texel, and clear outside them."""
    lv = spec["leaves"]
    n = FLAT_PX
    yy, xx = (np.mgrid[0:n, 0:n].astype(np.float32) + 0.5) / n * 2 - 1
    flat = spec["flat"]
    count = max(spec["ring"]["count"], 0) if len(flat) > 1 else 0
    domes = [(0.0, 0.0, flat[0][1], 0.08)]
    for i in range(count):
        a = 2 * math.pi * i / count + rng.uniform(-0.3, 0.3)
        out = flat[1][0] * rng.uniform(0.9, 1.1)
        domes.append((out * math.cos(a), out * math.sin(a), flat[1][1] * rng.uniform(0.9, 1.08), -0.02 - 0.06 * (i % 2)))
    light = np.full((n, n), -9.0, np.float32)
    for cx, cy, r, lift in domes:
        d = np.hypot(xx - cx, yy - cy) / r
        # A ragged rim, so no crown is a clean circle.
        d = d * (1 + 0.1 * np.sin(np.arctan2(yy - cy, xx - cx) * rng.integers(5, 9) + rng.uniform(0, 6.28)))
        light = np.maximum(light, np.where(d <= 1.0, lv["top"] - lv["fall"] * d ** 1.5 + lift, -9.0))
    inside = light > -8.0
    grain = rng.uniform(-1, 1, (n, n)).astype(np.float32)
    light += lv["grain"] * (grain + np.roll(grain, 1, 0) + np.roll(grain, 1, 1)) / 3
    img = np.zeros((n, n, 4), np.float32)
    # Clear texels carry the body colour, so a mip level's edges do not darken.
    img[..., :3] = np.array(spec["colours"][1], np.float32)
    img[inside, :3] = ct.shade(spec["colours"], light)[inside]
    img[inside, 3] = 1.0
    return img


def build_flat(spec, mat, name):
    """The flat canopy: one square of the crown's diameter, its corner normals leaning outward."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    h = spec["crown"] / 2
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
        rng = np.random.default_rng(spec["seed"])
        atlas = vb.make_image(name + "_atlas", ct.draw_texture(spec, rng))
        near = ct.build_near(spec, vb.atlas_material(name, atlas), rng, name)
        top = vb.make_image(name + "_flat", draw_flat(spec, rng))
        far = build_flat(spec, vb.atlas_material(name + "_far", top), name + "_far")
        for obj in (near, far):
            vb.report(obj, vb.export_glb(obj, args.out, args.chapter, obj.name), [])
        if args.render:
            os.makedirs(args.render, exist_ok=True)
            atlas.save_render(os.path.join(args.render, "C2_%s_atlas.png" % name))
            top.save_render(os.path.join(args.render, "C2_%s_flat.png" % name))


if __name__ == "__main__":
    main()
