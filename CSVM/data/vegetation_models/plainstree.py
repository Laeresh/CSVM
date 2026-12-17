"""Generates the Plains' own trees under PLAINS/: cedar, the eastern red cedar of a shelterbelt's outer rows,
deadtree, a leafless dead tree for derelict farms and pirate bases, and cottonwood, the broadleaf of the belts and
yards, each with a cheap _far stand-in. No card exists for any of them: the original has no plains, so the models
stand where GeneratedTrees places them.

The cedar is a short trunk under stacked cones of dark blue-green foliage, each tier's rim ragged; its far model is
one cone. The dead tree is a weathered grey trunk forking three times into bare limbs and twigs; its far model keeps
the trunk and the first limbs. Those four share one atlas: two foliage cells (lit, shaded), grey bark and red-brown
bark. The cottonwood is citytree's builder at a broader, lower crown in a pale dusty olive over light grey bark, on
its own atlas. Heights are TUNE (about 6 to 8 m for the cedar, 9 to 10 m for the dead tree and the cottonwood,
before GeneratedTrees' scale).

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

import citytree as ct  # noqa: E402
import veg_blender as vb  # noqa: E402

# The cottonwood: citytree's crown spread wider and lower, dusty olive leaves, pale grey bark. TUNE in game.
COTTONWOOD = {
    **ct.SPEC,
    "seed": 61,
    "colours": ((0.150, 0.165, 0.095), (0.315, 0.335, 0.200), (0.540, 0.545, 0.370)),
    "bark": ((0.42, 0.41, 0.38), (0.50, 0.49, 0.46), (0.26, 0.25, 0.23)),
    "trunk": {"r": (0.32, 0.21), "clear": 2.8, "top": 6.4, "sides": 5},
    "limbs": {"count": 3, "r": 0.14, "sides": 3},
    "top": {"r": 3.2, "z": 7.6, "squash": 0.7},
    "ring": {"count": 6, "out": (2.8, 3.6), "r": (2.3, 2.9), "z": (5.8, 6.6), "squash": 0.7},
    "lumps": 0.3,
    "far": {"r": 5.6, "z": 6.4, "squash": 0.62, "sides": 6, "rings": (60.0, 120.0), "trunk_sides": 3},
}

SPEC = {
    "seed": 83,
    # sRGB foliage shade, body and highlight: a red cedar's dark blue-green. TUNE in game.
    "foliage": ((0.055, 0.085, 0.060), (0.110, 0.160, 0.105), (0.200, 0.260, 0.160)),
    # Dead wood, sun-bleached grey with dark cracks; the cedar's red-brown bark.
    "grey": ((0.30, 0.29, 0.27), (0.52, 0.50, 0.46), (0.16, 0.15, 0.14)),
    "brown": ((0.26, 0.17, 0.12), (0.38, 0.26, 0.18), (0.15, 0.10, 0.08)),
    "cedar": {"trunk": (0.18, 1.0), "tiers": ((2.3, 0.6, 3.2), (1.9, 2.1, 2.9), (1.4, 3.6, 2.6), (0.8, 5.0, 2.4)),
              "sides": 7, "rag": 0.18, "far": {"r": 2.2, "z": 0.6, "h": 6.8, "sides": 5}},
    # Radii hold a limb at a pixel or more from 130 m. TUNE.
    "dead": {"trunk": {"r": (0.44, 0.25), "top": 4.2, "sides": 5}, "limbs": 4, "limb_len": (3.0, 4.2), "limb_r": 0.22,
             "forks": (2, 3), "fork_len": (1.6, 2.6), "fork_r": 0.12, "twigs": 2, "twig_len": (0.8, 1.4), "twig_r": 0.06,
             "rise": (0.45, 0.8)},
}

SIZE = 256
CELL = 128
# Cells (u0, v0) in UV: lit foliage, shaded foliage, grey bark, brown bark.
LIT, SHADED, GREY, BROWN = (0.0, 0.0), (0.5, 0.0), (0.0, 0.5), (0.5, 0.5)


def noise(rng, smooth_x, smooth_y):
    n = rng.standard_normal((CELL, CELL)).astype(np.float32)
    for _ in range(smooth_x):
        n = (n + np.roll(n, 1, 1) + np.roll(n, -1, 1)) / 3
    for _ in range(smooth_y):
        n = (n + np.roll(n, 1, 0) + np.roll(n, -1, 0)) / 3
    return n / n.std()


def fill(img, cell, cols, light):
    dark, mid, high = (np.array(c, np.float32) for c in cols)
    t = np.clip(light, 0.0, 1.0)[..., None]
    col = np.where(t < 0.5, dark + (mid - dark) * (t / 0.5), mid + (high - mid) * ((t - 0.5) / 0.5))
    x0, y0 = int(cell[0] * SIZE), int(cell[1] * SIZE)
    img[y0:y0 + CELL, x0:x0 + CELL, :3] = col
    img[y0:y0 + CELL, x0:x0 + CELL, 3] = 1.0


def draw_texture(spec, rng):
    img = np.zeros((SIZE, SIZE, 4), np.float32)
    # Scale-like sprays: fine noise over a broad one, lit and shaded.
    for cell, lift in ((LIT, 0.12), (SHADED, -0.12)):
        fill(img, cell, spec["foliage"], 0.5 + lift + 0.18 * noise(rng, 1, 1) + 0.12 * noise(rng, 4, 4))
    # Bark: long grain up the trunk (v), dark cracks where the grain dips.
    for cell, cols in ((GREY, spec["grey"]), (BROWN, spec["brown"])):
        grain = noise(rng, 1, 8)
        fill(img, cell, (cols[2], cols[0], cols[1]), np.where(grain < -1.0, 0.1, 0.55 + 0.2 * grain))
    return img


def prism(bm, uv, normals, a, b, ra, rb, sides, cell):
    """An open prism from point a (radius ra) to b (rb), its UVs round a bark cell, normals out from its axis."""
    axis = (b - a).normalized()
    side = axis.orthogonal().normalized()
    other = axis.cross(side)
    rings = []
    for p, r in ((a, ra), (b, rb)):
        ring = []
        for k in range(sides):
            ang = 2 * math.pi * k / sides
            out = side * math.cos(ang) + other * math.sin(ang)
            v = bm.verts.new(p + out * r)
            normals[v] = out
            ring.append(v)
        rings.append(ring)
    for k in range(sides):
        j = (k + 1) % sides
        f = bm.faces.new((rings[0][k], rings[0][j], rings[1][j], rings[1][k]))
        u0, u1 = cell[0] + 0.5 * k / sides, cell[0] + 0.5 * (k + 1) / sides
        for loop, c in zip(f.loops, ((u0, cell[1]), (u1, cell[1]), (u1, cell[1] + 0.5), (u0, cell[1] + 0.5))):
            loop[uv].uv = c


def cone(bm, uv, normals, base, r, h, sides, rag, cell, rng):
    """A cone from a ragged rim at base to its apex h above, UVs as a disc on the cell, normals out and up."""
    apex = bm.verts.new(base + Vector((0, 0, h)))
    normals[apex] = Vector((0, 0, 1))
    turn = rng.uniform(0, 2 * math.pi)
    rim = []
    for k in range(sides):
        ang = turn + 2 * math.pi * k / sides
        q = r * (1.0 + rag * rng.uniform(-1, 1))
        out = Vector((math.cos(ang), math.sin(ang), 0))
        v = bm.verts.new(base + out * q + Vector((0, 0, rng.uniform(-0.15, 0.15))))
        normals[v] = (out + Vector((0, 0, r / h))).normalized()
        rim.append((v, (cell[0] + 0.25 + 0.24 * math.cos(ang), cell[1] + 0.25 + 0.24 * math.sin(ang))))
    for k in range(sides):
        a, b = rim[k], rim[(k + 1) % sides]
        f = bm.faces.new((apex, a[0], b[0]))
        for loop, c in zip(f.loops, ((cell[0] + 0.25, cell[1] + 0.25), a[1], b[1])):
            loop[uv].uv = c


def start():
    bm = bmesh.new()
    return bm, bm.loops.layers.uv.new("UVMap"), {}


def finish(name, bm, normals, mat):
    bm.verts.index_update()
    return vb.mesh_object(name, bm, [normals[v] for v in bm.verts], mat)


def build_cedar(spec, mat, rng):
    c = spec["cedar"]
    bm, uv, normals = start()
    prism(bm, uv, normals, Vector((0, 0, 0)), Vector((0, 0, c["trunk"][1])), c["trunk"][0], c["trunk"][0] * 0.7, 4, BROWN)
    for i, (r, z, h) in enumerate(c["tiers"]):
        cone(bm, uv, normals, Vector((0, 0, z)), r, h, c["sides"], c["rag"], LIT if i % 2 else SHADED, rng)
    return finish("cedar", bm, normals, mat)


def build_cedar_far(spec, mat, rng):
    c, f = spec["cedar"], spec["cedar"]["far"]
    bm, uv, normals = start()
    prism(bm, uv, normals, Vector((0, 0, 0)), Vector((0, 0, f["z"])), c["trunk"][0], c["trunk"][0] * 0.7, 3, BROWN)
    cone(bm, uv, normals, Vector((0, 0, f["z"])), f["r"], f["h"], f["sides"], 0.0, LIT, rng)
    return finish("cedar_far", bm, normals, mat)


def branch(bm, uv, normals, at, heading, length, rise, r):
    """A limb from at, leaning out along heading and up by rise, as a 3-sided prism; returns its tip."""
    d = Vector((math.cos(heading), math.sin(heading), 0)) * (1.0 - rise) + Vector((0, 0, rise))
    tip = at + d.normalized() * length
    prism(bm, uv, normals, at, tip, r, r * 0.55, 3, GREY)
    return tip


def dead_limbs(spec, rng):
    """The first limbs as (height, heading, length, rise), drawn once so the far model keeps the near one's shape.
    They leave the upper trunk in a spiral, the lowest lowest."""
    d = spec["dead"]
    turn = rng.uniform(0, 2 * math.pi)
    return [(d["trunk"]["top"] * (0.6 + 0.4 * i / d["limbs"]), turn + 2 * math.pi * i / d["limbs"] + rng.uniform(-0.3, 0.3),
             rng.uniform(*d["limb_len"]), rng.uniform(*d["rise"])) for i in range(d["limbs"])]


def build_dead(spec, mat, rng, limbs, far):
    d = spec["dead"]
    t = d["trunk"]
    bm, uv, normals = start()
    top = Vector((0, 0, t["top"]))
    prism(bm, uv, normals, Vector((0, 0, 0)), top, t["r"][0], t["r"][1], 3 if far else t["sides"], GREY)
    for z, heading, length, rise in limbs:
        tip = branch(bm, uv, normals, Vector((0, 0, z)), heading, length, rise, d["limb_r"])
        if far:
            continue
        for _ in range(rng.integers(d["forks"][0], d["forks"][1] + 1)):
            h2 = heading + rng.uniform(-0.9, 0.9)
            tip2 = branch(bm, uv, normals, tip, h2, rng.uniform(*d["fork_len"]), rng.uniform(*d["rise"]), d["fork_r"])
            for _ in range(d["twigs"]):
                branch(bm, uv, normals, tip2, h2 + rng.uniform(-1.0, 1.0), rng.uniform(*d["twig_len"]), rng.uniform(*d["rise"]), d["twig_r"])
    return finish("deadtree_far" if far else "deadtree", bm, normals, mat)


def main(spec):
    args = vb.parse_args(["PLAINS"])
    vb.reset_scene()
    rng = np.random.default_rng(spec["seed"])
    atlas = vb.make_image("plainstree_atlas", draw_texture(spec, rng))
    mat = vb.atlas_material("plainstree", atlas)
    limbs = dead_limbs(spec, rng)
    objs = [build_cedar(spec, mat, rng), build_cedar_far(spec, mat, rng),
            build_dead(spec, mat, rng, limbs, False), build_dead(spec, mat, rng, limbs, True)]
    crng = np.random.default_rng(COTTONWOOD["seed"])
    cmat = vb.atlas_material("cottonwood", vb.make_image("cottonwood_atlas", ct.draw_texture(COTTONWOOD, crng)))
    objs += [ct.build_near(COTTONWOOD, cmat, crng, "cottonwood"), ct.build_far(COTTONWOOD, cmat, crng, "cottonwood_far")]
    for obj in objs:
        vb.report(obj, vb.export_glb(obj, args.out, args.chapter, obj.name), [])
    if args.render:
        os.makedirs(args.render, exist_ok=True)
        atlas.save_render(os.path.join(args.render, "PLAINS_plainstree_atlas.png"))


main(SPEC)
