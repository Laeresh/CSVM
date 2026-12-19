"""Generates the tumbleweed that rolls across the Plains and the desert under PLAINS/: a loose ball of dry,
tangled stems. No card exists for it: the original has no tumbleweed, and GeneratedTumbleweeds rolls it.

The ball is a few discs crossed through its centre at seeded turns, each one alpha-masked picture of a tangle:
wobbly arcs of straw and grey-brown stems, thickest toward the rim, so the outline reads from every side and the
middle stays see-through. The normals point out from the centre, so it shades as one volume. Unlike the trees,
its pivot is the ball's centre, which it rolls about. The radius is TUNE, before GeneratedTumbleweeds' scale.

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
from mathutils import Matrix, Vector  # noqa: E402

import veg_blender as vb  # noqa: E402

SPEC = {
    "seed": 47,
    "radius": 0.45,
    "discs": 9,
    "sides": 10,
    # Each disc's centre pushed off the ball's by up to this share of the radius, so no outline is one circle.
    "offset": 0.12,
    # sRGB stem colours from dark to light: weathered straw to bleached straw. TUNE in game.
    "colours": ((0.55, 0.47, 0.33), (0.74, 0.65, 0.48), (0.88, 0.81, 0.65)),
    # Twigs: how many, their width in pixels, length in pixels, and alpha.
    "twigs": {"count": 700, "width": 1.6, "length": (14, 46), "alpha": 1.0},
    # The ball's alpha falls from 1 at this share of the radius to 0 at the rim, and twigs start ever rarer
    # toward it, so the edge is a thin, ragged fringe.
    "soft_from": 0.6,
}

SIZE = 256


def draw_texture(spec, rng):
    """The tangle: short bent twigs in every direction, dense in the middle and thinning to a ragged fringe at the rim.
    A twig's alpha is spec alpha, faded toward the rim; 0 between twigs."""
    img = np.zeros((SIZE, SIZE, 4), np.float32)
    tw = spec["twigs"]
    c = SIZE / 2
    rim = c - 3
    cols = [np.array(x, np.float32) for x in spec["colours"]]
    k = int(math.ceil(tw["width"]))
    offs = [(dx, dy) for dx in range(-k, k + 1) for dy in range(-k, k + 1) if dx * dx + dy * dy <= (tw["width"] / 2 + 0.25) ** 2]
    placed = 0
    while placed < tw["count"]:
        # Uniform over the disc, kept with a share falling to 0 at the rim.
        r0 = rim * math.sqrt(rng.uniform())
        if rng.uniform() > 1 - (r0 / rim) ** 2:
            continue
        placed += 1
        a0, head = rng.uniform(0, 2 * math.pi), rng.uniform(0, 2 * math.pi)
        length, bend = rng.uniform(*tw["length"]), rng.uniform(-0.06, 0.06)
        n = int(length) + 2
        heading = head + bend * np.arange(n)
        xs = c + r0 * math.cos(a0) + np.cumsum(np.cos(heading))
        ys = c + r0 * math.sin(a0) + np.cumsum(np.sin(heading))
        r = np.hypot(xs - c, ys - c)
        keep = r < rim
        xs, ys, r = xs[keep], ys[keep], r[keep]
        fade = np.clip((rim - r) / (rim * (1 - spec["soft_from"])), 0.0, 1.0)
        light = float(np.clip(rng.normal(0.55, 0.2), 0.0, 1.0))
        col = cols[0] + (cols[1] - cols[0]) * (light / 0.5) if light < 0.5 else cols[1] + (cols[2] - cols[1]) * ((light - 0.5) / 0.5)
        for dx, dy in offs:
            ix = np.clip(np.round(xs).astype(int) + dx, 0, SIZE - 1)
            iy = np.clip(np.round(ys).astype(int) + dy, 0, SIZE - 1)
            img[iy, ix, :3] = col
            img[iy, ix, 3] = np.maximum(img[iy, ix, 3], tw["alpha"] * fade)
    # The stems' mean colour under the clear texels, so the mips' edges do not darken.
    on = img[..., 3] > 0
    img[~on, :3] = img[on, :3].mean(axis=0)
    return img


def build(spec, mat, rng):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    normals = {}
    r, sides = spec["radius"], spec["sides"]
    for d in range(spec["discs"]):
        # Seeded turns spread over the sphere: the golden-angle spiral of disc normals, jittered.
        z = 1 - 2 * (d + 0.5) / spec["discs"]
        phi = d * math.pi * (3 - math.sqrt(5)) + rng.uniform(-0.3, 0.3)
        n = Vector((math.sqrt(1 - z * z) * math.cos(phi), math.sqrt(1 - z * z) * math.sin(phi), z)).normalized()
        rot = n.to_track_quat("Z", "Y").to_matrix() @ Matrix.Rotation(rng.uniform(0, 2 * math.pi), 3, "Z")
        shift = rot @ Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)) * r * spec["offset"]
        centre = bm.verts.new(shift)
        normals[centre] = n
        rim = []
        for k in range(sides):
            ang = 2 * math.pi * k / sides
            p = shift + rot @ Vector((math.cos(ang), math.sin(ang), 0)) * r * rng.uniform(0.9, 1.05)
            v = bm.verts.new(p)
            normals[v] = p.normalized()
            rim.append((v, (0.5 + 0.5 * math.cos(ang), 0.5 + 0.5 * math.sin(ang))))
        for k in range(sides):
            a, b = rim[k], rim[(k + 1) % sides]
            f = bm.faces.new((centre, a[0], b[0]))
            for loop, c in zip(f.loops, ((0.5, 0.5), a[1], b[1])):
                loop[uv].uv = c
    bm.verts.index_update()
    return vb.mesh_object("tumbleweed", bm, [normals[v] for v in bm.verts], mat)


def main(spec):
    args = vb.parse_args(["PLAINS"])
    vb.reset_scene()
    rng = np.random.default_rng(spec["seed"])
    atlas = vb.make_image("tumbleweed_atlas", draw_texture(spec, rng))
    obj = build(spec, vb.atlas_material("tumbleweed", atlas), rng)
    vb.report(obj, vb.export_glb(obj, args.out, args.chapter, obj.name), [])
    if args.render:
        os.makedirs(args.render, exist_ok=True)
        atlas.save_render(os.path.join(args.render, "PLAINS_tumbleweed_atlas.png"))


main(SPEC)
