"""Bakes the forest canopy surface's tile from the C7 middle-tier trees.

The tile is the forest seen straight down over a square that repeats: the trees of APPALACHIA/ at the palette's
species shares, on a jittered grid at the forest's spacing, each copied across the square's edges so the tile wraps.
GeneratedForest's canopy surface multiplies its RGB by the tree-tint field and takes its normal from A.

Writes <out>/canopy_tile.png.bin (PNG bytes): RGB the leaves' own untinted colour in sRGB (the broadleaf grey, the
conifers' green, the snag's wood), A the canopy height over the tallest crown, 0 in a gap. The game ships it.

Run headless:

  blender -b --factory-startup --python CSVM/data/vegetation_models/canopytile.py -- --out DIR
      [--metres 96] [--px 1024] [--spacing 5.6] [--seed 7]
"""

import argparse
import json
import math
import os
import shutil
import sys
import tempfile

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import veg_blender as vb  # noqa: E402

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "APPALACHIA")
SS = 2


def emit_material(name, image, height_top):
    """Emits the atlas colour (height_top None) or the world height over height_top, cut by the atlas alpha."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        if n.type != "OUTPUT_MATERIAL":
            nt.nodes.remove(n)
    out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
    tex, rnd = nt.nodes.new("ShaderNodeTexImage"), nt.nodes.new("ShaderNodeMath")
    tex.image = image
    rnd.operation = "ROUND"
    emit, clear, mix = nt.nodes.new("ShaderNodeEmission"), nt.nodes.new("ShaderNodeBsdfTransparent"), nt.nodes.new("ShaderNodeMixShader")
    if height_top is None:
        nt.links.new(tex.outputs["Color"], emit.inputs["Color"])
    else:
        geo, xyz, div = nt.nodes.new("ShaderNodeNewGeometry"), nt.nodes.new("ShaderNodeSeparateXYZ"), nt.nodes.new("ShaderNodeMath")
        div.operation = "DIVIDE"
        div.inputs[1].default_value = height_top
        nt.links.new(geo.outputs["Position"], xyz.inputs[0])
        nt.links.new(xyz.outputs[2], div.inputs[0])
        nt.links.new(div.outputs[0], emit.inputs["Color"])
    nt.links.new(tex.outputs["Alpha"], rnd.inputs[0])
    nt.links.new(rnd.outputs[0], mix.inputs[0])
    nt.links.new(clear.outputs[0], mix.inputs[1])
    nt.links.new(emit.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs["Surface"])
    return mat


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", required=True)
    p.add_argument("--metres", type=float, default=96.0)
    p.add_argument("--px", type=int, default=1024)
    p.add_argument("--spacing", type=float, default=5.6)
    p.add_argument("--seed", type=int, default=7)
    a = p.parse_args(argv)
    vb.reset_scene()
    scene = bpy.context.scene
    palette = json.load(open(os.path.join(FOLDER, "palette.json"), encoding="utf-8"))
    tmp = tempfile.mkdtemp()
    protos = []
    for sp in palette["species"]:
        for m in sp["mid"]:
            glb = os.path.join(tmp, m + ".glb")
            shutil.copy(os.path.join(FOLDER, m + ".glb.bin"), glb)
            before = set(bpy.data.objects)
            bpy.ops.import_scene.gltf(filepath=glb)
            obj = next(o for o in bpy.data.objects if o not in before and o.type == "MESH")
            obj.hide_render = True
            protos.append((sp["share"] / len(sp["mid"]), obj))
    top = max(o.dimensions.z for _, o in protos) * 1.25
    shares = np.array([s for s, _ in protos])
    shares /= shares.sum()

    rng = np.random.default_rng(a.seed)
    n = int(round(a.metres / a.spacing))
    step = a.metres / n
    placed = []
    for j in range(n):
        for i in range(n):
            x, y = (i + rng.uniform()) * step, (j + rng.uniform()) * step
            src = protos[rng.choice(len(protos), p=shares)][1]
            s, yaw = rng.uniform(0.8, 1.2), rng.uniform(0, 2 * math.pi)
            for ox in (-a.metres, 0.0, a.metres):
                for oy in (-a.metres, 0.0, a.metres):
                    px, py = x + ox, y + oy
                    if -12 < px < a.metres + 12 and -12 < py < a.metres + 12:
                        o = src.copy()
                        o.location = (px, py, 0.0)
                        o.rotation_euler = (0.0, 0.0, yaw)
                        o.scale = (s, s, s)
                        o.hide_render = False
                        scene.collection.objects.link(o)
                        placed.append(o)

    cam = bpy.data.objects.new("tile_cam", bpy.data.cameras.new("tile_cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = a.metres
    cam.data.clip_end = 1000
    cam.location = (a.metres / 2, a.metres / 2, 300)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 16
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = a.px * SS
    scene.render.resolution_percentage = 100
    fmt = scene.render.image_settings
    fmt.file_format, fmt.color_depth, fmt.color_mode = "OPEN_EXR", "32", "RGBA"

    images = {o.data: next(nd for nd in o.data.materials[0].node_tree.nodes if nd.type == "TEX_IMAGE").image for _, o in protos}
    passes = {}
    for label, height in (("colour", None), ("height", top)):
        for mesh, image in images.items():
            mesh.materials[0] = emit_material(f"{label}_{mesh.name}", image, height)
        scene.view_settings.view_transform = "Standard" if label == "colour" else "Raw"
        px = vb._render_exr(os.path.join(tmp, label + ".exr"))
        passes[label] = px.reshape(a.px, SS, a.px, SS, 4).mean(axis=(1, 3))

    colour, height = passes["colour"], passes["height"]
    cover = np.clip(colour[..., 3], 1e-4, 1.0)
    # The EXR is premultiplied and linear; a gap keeps the dark of the ground under the canopy.
    rgb = np.where(colour[..., 3:4] > 1e-3, colour[..., :3] / cover[..., None], 0.03)
    rgb = rgb * cover[..., None] + 0.03 * (1 - cover[..., None])
    h = np.clip(height[..., 0] / cover, 0.0, 1.0) * (colour[..., 3] > 1e-3)
    out = np.concatenate([vb._srgb(rgb), h[..., None]], axis=2)
    out = (np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)[::-1]
    os.makedirs(a.out, exist_ok=True)
    path = os.path.join(a.out, "canopy_tile.png.bin")
    vb.write_png(path, out)
    print(f"canopy tile {path}: {len(placed)} trees over {a.metres:g} m, top {top:.1f} m, cover {float(cover.mean()):.2f}, "
          f"mean rgb {[round(float(c), 3) for c in rgb.reshape(-1, 3).mean(axis=0)]}")
    shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    main()
