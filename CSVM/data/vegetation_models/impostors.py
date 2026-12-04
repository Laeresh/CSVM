"""Bakes the forest stand-in (impostor) for each APPALACHIA middle-tier tree from its hero model.

The impostor is three upright cards crossed at 60 degrees, each cut to a hexagon round its view's leaves, and one
level card at the crown's widest height: 14 triangles. Side views from the three headings and a view straight down are rendered orthographically from the hero
model's own atlas colour (emission, no light: the game's sun term shades the cards on their dome normals), so the
per-tree tint colours the neutral grey leaves as it does on the models. Across the level view, a level card is hidden
inside the side cards' silhouette.

The atlas is 1024 x 512 with the four 256 px views in its left half: the right half holds Godot's wood quarter
(u >= 0.5, v <= 0.5), which the forest leaves untinted. Transparent texels take the colour of their nearest leaves, so
neither a mip nor the card's edge fringes dark or white.

Writes <out>/APPALACHIA/<mid>_imp.glb.bin per middle-tier model (oak_imp, oak2_imp, ...). GeneratedForest draws them past the middle band.

Run headless:

  blender -b --factory-startup --python CSVM/data/vegetation_models/impostors.py -- [--out DIR] [--px 256] [--only SPECIES ...]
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
import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

import veg_blender as vb  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
FOLDER = os.path.join(HERE, "APPALACHIA")
SS = 4
HEADINGS = (0.0, 60.0, 120.0)
# Blender UV origin of each view's cell: the atlas' left half, clear of the wood quarter.
CELLS = ((0.0, 0.5), (0.25, 0.5), (0.0, 0.0), (0.25, 0.0))


def emit_material(image):
    mat = bpy.data.materials.new("imp_emit")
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
    nt.links.new(tex.outputs["Color"], emit.inputs["Color"])
    nt.links.new(tex.outputs["Alpha"], rnd.inputs[0])
    nt.links.new(rnd.outputs[0], mix.inputs[0])
    nt.links.new(clear.outputs[0], mix.inputs[1])
    nt.links.new(emit.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs["Surface"])
    return mat


def resample(img, x0, x1, y0, y1, px):
    """The (px, px) linear resample of img's region [x0, x1) x [y0, y1) in pixel units, row 0 at the bottom."""
    h, w, _ = img.shape
    xs = np.clip(x0 + (np.arange(px) + 0.5) * (x1 - x0) / px - 0.5, 0, w - 1)
    ys = np.clip(y0 + (np.arange(px) + 0.5) * (y1 - y0) / px - 0.5, 0, h - 1)
    xi, yi = np.floor(xs).astype(int), np.floor(ys).astype(int)
    xf, yf = (xs - xi)[None, :, None], (ys - yi)[:, None, None]
    xj, yj = np.minimum(xi + 1, w - 1), np.minimum(yi + 1, h - 1)
    a = img[yi][:, xi] * (1 - xf) + img[yi][:, xj] * xf
    b = img[yj][:, xi] * (1 - xf) + img[yj][:, xj] * xf
    return a * (1 - yf) + b * yf


def close(alpha, r, cut=0.22, soft=0.3):
    """Fills a crown's holes so its cover survives the mips: alpha blurred over r texels, then cut back to a ragged edge."""
    blur = alpha.copy()
    for axis in (0, 1):
        acc = np.zeros_like(blur)
        for d in range(-r, r + 1):
            acc += np.roll(blur, d, axis)
        blur = acc / (2 * r + 1)
    return np.clip(np.maximum(alpha, (blur - cut) / soft), 0.0, 1.0)


def bleed(rgb, alpha):
    """Spreads the leaves' colour into transparent texels, nearest first."""
    have = alpha > 0.02
    rgb = rgb * have[..., None]
    for _ in range(64):
        if have.all():
            break
        acc = np.zeros_like(rgb)
        cnt = np.zeros(have.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            acc += np.roll(np.roll(rgb * have[..., None], dy, 0), dx, 1)
            cnt += np.roll(np.roll(have, dy, 0), dx, 1)
        grow = ~have & (cnt > 0)
        rgb[grow] = acc[grow] / cnt[grow][:, None]
        have = have | grow
    return rgb


def outline(alpha, pad=1.5):
    """A hexagon round a side view's leaves, as (u, v) fractions of the card from its bottom left, counter-clockwise.

    Each side runs base corner, widest row, top corner; the corners sit where the straight edges just clear every row.
    """
    px = alpha.shape[0]
    rows = [y for y in range(px) if (alpha[y] > 0.05).any()]
    lo, hi = rows[0], rows[-1]
    left = {y: int(np.nonzero(alpha[y] > 0.05)[0][0]) for y in rows}
    right = {y: int(np.nonzero(alpha[y] > 0.05)[0][-1]) + 1 for y in rows}

    def side(edge, sign):
        m = max(rows, key=lambda y: sign * edge[y])
        far = sign * edge[m]
        base = max([sign * edge[lo]] + [(sign * edge[y] - far * (y - lo) / (m - lo)) / (1 - (y - lo) / (m - lo)) for y in rows if lo < y < m])
        top = max([sign * edge[hi]] + [(sign * edge[y] - far * (hi - y) / (hi - m)) / (1 - (hi - y) / (hi - m)) for y in rows if m < y < hi])
        return [sign * (c + pad) for c in (base, far, top)], m

    (r0, rm, rt), ym_r = side(right, 1)
    (l0, lm, lt), ym_l = side(left, -1)

    def f(x, y):
        return (min(max(x / px, 0.0), 1.0), min(max(y / px, 0.0), 1.0))

    return [f(l0, lo - pad), f(r0, lo - pad), f(rm, ym_r), f(rt, hi + 1 + pad), f(lt, hi + 1 + pad), f(lm, ym_l)]


def polygon_area(pts):
    return 0.5 * abs(sum(x0 * y1 - x1 * y0 for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1])))


def bake(hero_obj, px, tmp):
    """The four views' (px, px, 4) straight-alpha linear RGBA, the crown radius, height and level card height."""
    me = hero_obj.data
    v = np.array([(hero_obj.matrix_world @ p.co)[:] for p in me.vertices])
    radius, height = float(np.sqrt(v[:, 0] ** 2 + v[:, 1] ** 2).max()), float(v[:, 2].max())
    upper = v[v[:, 2] > 0.35 * height]
    bins = np.linspace(0.35 * height, height, 12)
    widest = [np.sqrt(upper[(upper[:, 2] >= a) & (upper[:, 2] < b)][:, :2] ** 2).sum(axis=1).max(initial=0) for a, b in zip(bins, bins[1:])]
    level = float(bins[int(np.argmax(widest))] + (bins[1] - bins[0]) / 2)
    scene = bpy.context.scene
    cam = bpy.data.objects.new("imp_cam", bpy.data.cameras.new("imp_cam"))
    cam.data.type = "ORTHO"
    cam.data.clip_end = 1000
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.resolution_x = scene.render.resolution_y = px * SS
    views, rights = [], []
    for k, heading in enumerate(HEADINGS + (None,)):
        if heading is None:
            side = 2 * radius
            cam.location = (0.0, 0.0, height + 100)
            cam.rotation_euler = (0.0, 0.0, 0.0)
            cam.data.ortho_scale = side
            rgba = vb._render_exr(os.path.join(tmp, f"v{k}.exr"))
            n = px * SS
            views.append(resample(rgba, 0, n, 0, n, px))
            continue
        d = Vector((math.cos(math.radians(heading)), math.sin(math.radians(heading)), 0.0))
        size = max(2 * radius, height)
        cam.data.ortho_scale = size
        cam.location = Vector((0.0, 0.0, height / 2)) - d * 100
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        bpy.context.view_layer.update()
        rights.append(Vector(cam.matrix_world.col[0][:3]).normalized())
        rgba = vb._render_exr(os.path.join(tmp, f"v{k}.exr"))
        n = px * SS
        scale = n / size
        # The square image covers size x size about (0, height / 2); the card is [-radius, radius] x [0, height].
        x0, x1 = n / 2 - radius * scale, n / 2 + radius * scale
        y0, y1 = n / 2 - height / 2 * scale, n / 2 + height / 2 * scale
        views.append(resample(rgba, x0, x1, y0, y1, px))
    bpy.data.objects.remove(cam)
    out = []
    for k, premult in enumerate(views):
        seen = np.clip(premult[..., 3], 0, 1)
        # The top view closes to a whole roof: seen from above, neighbours' level cards overlap into a canopy with no ground between.
        # A snag (bare branches, under a fifth covered) has no roof to close.
        roof = k == 3 and (seen > 0.5).mean() > 0.2
        a = close(close(seen, px // 10, 0.08, 0.15), max(2, px // 64)) if roof else close(seen, max(2, px // 64))
        # Colour comes from the leaves actually rendered; the texels closing adds take their nearest leaves' colour.
        rgb = np.where(seen[..., None] > 1e-3, premult[..., :3] / np.maximum(seen[..., None], 1e-3), 0)
        out.append(np.concatenate([bleed(rgb, seen), a[..., None]], axis=2))
    return out, rights, radius, height, level


# The level card is drawn wider than the crown it was baked from: the top view's leaves cover under half its square,
# so at true size a stand of impostors seen from above leaves ground between crowns that the hero canopy closes.
TOP_SPREAD = 1.6


def card_object(name, rights, radius, height, level, atlas, outlines):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new()
    centre = Vector((0.0, 0.0, 0.55 * height))
    normals = []

    def quad(corners, cell, centre=centre):
        verts = [bm.verts.new(c) for c in corners]
        normals.extend((c - centre).normalized() for c in corners)
        face = bm.faces.new(verts)
        u0, v0 = cell
        for loop, (a, b) in zip(face.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
            loop[uv].uv = (u0 + a * 0.25, v0 + b * 0.5)

    # Each side card is cut to its view's hexagon outline, so the clear corners of the square cost no fill.
    def poly(points, place, cell):
        verts = [bm.verts.new(place(u, v)) for u, v in points]
        normals.extend((vt.co - centre).normalized() for vt in verts)
        face = bm.faces.new(verts)
        u0, v0 = cell
        for loop, (u, v) in zip(face.loops, points):
            loop[uv].uv = (u0 + u * 0.25, v0 + v * 0.5)

    for r, cell, hexagon in zip(rights, CELLS, outlines):
        poly(hexagon, lambda u, v, r=r: r * (radius * (2 * u - 1)) + Vector((0, 0, v * height)), cell)
    top = radius * TOP_SPREAD
    # The level card faces the sky: its normals spread from a point far below it, so seen from above it lights as a crown top.
    quad([Vector((-top, -top, level)), Vector((top, -top, level)), Vector((top, top, level)), Vector((-top, top, level))], CELLS[3], Vector((0.0, 0.0, level - 2.5 * top)))
    bm.verts.index_update()
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    return vb.mesh_object(name, bm, normals, vb.atlas_material(name, atlas))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=HERE)
    p.add_argument("--px", type=int, default=256)
    p.add_argument("--quads", action="store_true", help="whole square side cards, for a fill comparison")
    p.add_argument("--only", nargs="+", help="bake these species only (palette names); the others' files stay as they are")
    a = p.parse_args(argv)
    palette = json.load(open(os.path.join(FOLDER, "palette.json"), encoding="utf-8"))
    tmp = tempfile.mkdtemp()
    for sp in palette["species"]:
        if a.only and sp["name"] not in a.only:
            continue
        for mid, hero in zip(sp["mid"], sp["hero"]):
            vb.reset_scene()
            scene = bpy.context.scene
            scene.render.engine = "BLENDER_EEVEE"
            scene.eevee.taa_render_samples = 16
            scene.render.film_transparent = True
            scene.render.resolution_percentage = 100
            scene.view_settings.view_transform = "Standard"
            fmt = scene.render.image_settings
            fmt.file_format, fmt.color_depth, fmt.color_mode = "OPEN_EXR", "32", "RGBA"
            glb = os.path.join(tmp, hero + ".glb")
            shutil.copy(os.path.join(FOLDER, hero + ".glb.bin"), glb)
            bpy.ops.import_scene.gltf(filepath=glb)
            obj = next(o for o in bpy.data.objects if o.type == "MESH")
            image = next(nd for nd in obj.data.materials[0].node_tree.nodes if nd.type == "TEX_IMAGE").image
            obj.data.materials[0] = emit_material(image)
            views, rights, radius, height, level = bake(obj, a.px, tmp)
            atlas = np.zeros((a.px * 2, a.px * 4, 4), np.float32)
            for view, (u0, v0) in zip(views, CELLS):
                x, y = int(u0 * 4 * a.px), int(v0 * 2 * a.px)
                atlas[y:y + a.px, x:x + a.px] = view
            atlas[..., :3] = vb._srgb(atlas[..., :3])
            bpy.data.objects.remove(obj)
            outlines = [[(0, 0), (1, 0), (1, 1), (0, 1)] if a.quads else outline(v[..., 3]) for v in views[:3]]
            card = card_object(mid + "_imp", rights, radius, height, level, vb.make_image(mid + "_imp", atlas), outlines)
            path = vb.export_glb(card, a.out, "APPALACHIA", mid + "_imp")
            cover = [float((v[..., 3] > 0.5).mean()) for v in views]
            print(f"IMP {mid}_imp from {hero}: radius {radius:.1f} m height {height:.1f} m level card {level:.1f} m, "
                  f"{vb.triangles(card)} triangles, cover side/top {[round(c, 2) for c in cover]}, side card area {[round(polygon_area(o), 2) for o in outlines]}, {path}")
    shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    main()
