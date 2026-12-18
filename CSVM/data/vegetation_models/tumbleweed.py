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
    "discs": 7,
    "sides": 10,
    # sRGB stem colours from dark to light: weathered grey-brown to bleached straw. TUNE in game.
    "colours": ((0.30, 0.24, 0.17), (0.50, 0.41, 0.28), (0.70, 0.61, 0.45)),
    # Stems: how many arcs, their width in pixels, and the share of them hugging the rim.
    "stems": {"count": 140, "width": 2.2, "rim": 0.7},
}

SIZE = 256


def draw_texture(spec, rng):
    """The tangle, alpha 1 on a stem and 0 between, inside a circle of the texture's width."""
    img = np.zeros((SIZE, SIZE, 4), np.float32)
    st = spec["stems"]
    c = SIZE / 2
    rim = c - 3
    cols = [np.array(x, np.float32) for x in spec["colours"]]
    k = int(math.ceil(st["width"]))
    offs = [(dx, dy) for dx in range(-k, k + 1) for dy in range(-k, k + 1) if dx * dx + dy * dy <= (st["width"] / 2 + 0.5) ** 2]
    for _ in range(st["count"]):
        # An arc about the centre near the rim, or a chord-like one across the middle.
        r0 = rng.uniform(0.7, 0.97) * rim if rng.uniform() < st["rim"] else rng.uniform(0.15, 0.7) * rim
        a0 = rng.uniform(0, 2 * math.pi)
        span = rng.uniform(0.6, 2.2)
        wob, freq, phase = rng.uniform(0.03, 0.1) * rim, rng.uniform(2, 6), rng.uniform(0, 2 * math.pi)
        n = int(r0 * span * 2) + 2
        t = np.linspace(0.0, 1.0, n)
        a = a0 + span * t
        r = np.minimum(r0 + wob * np.sin(freq * a + phase), rim)
        xs, ys = c + r * np.cos(a), c + r * np.sin(a)
        light = float(np.clip(rng.normal(0.55, 0.2), 0.0, 1.0))
        col = cols[0] + (cols[1] - cols[0]) * (light / 0.5) if light < 0.5 else cols[1] + (cols[2] - cols[1]) * ((light - 0.5) / 0.5)
        for dx, dy in offs:
            ix = np.clip(np.round(xs).astype(int) + dx, 0, SIZE - 1)
            iy = np.clip(np.round(ys).astype(int) + dy, 0, SIZE - 1)
            img[iy, ix, :3] = col
            img[iy, ix, 3] = 1.0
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
        centre = bm.verts.new(Vector((0, 0, 0)))
        normals[centre] = n
        rim = []
        for k in range(sides):
            ang = 2 * math.pi * k / sides
            p = rot @ Vector((math.cos(ang), math.sin(ang), 0)) * r * rng.uniform(0.9, 1.05)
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
