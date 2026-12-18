"""Photo materials baked into a model's own texture: the second half of the shared generator.

A generator builds its faces on model_kit with a material table of photo materials (each a CC0
colour and normal map from a folder kept outside the repo, a real-world tile size and an optional
repaint), then bake() lays every drawn node of one texture set into a single atlas and bakes, in
Cycles:
- the materials' colour, sampled through their metric UV (UV0);
- ambient occlusion against the set's own geometry and a ground plane, so eaves, corners, porch
  ceilings and the foot of a wall darken;
- a grime mask, heavier near the ground and broken up by noise (coal dust and splash);
- the tangent-space normal of the photo materials in the atlas's own frame, for the Enhanced
  normal arm (SceneBuilder's ground normal lines), and the object-space normal with and without the
  maps, whose difference lit from above is the relief baked into the colour, so the Original mode,
  which draws the colour texture alone, keeps some of the photo's relief.

The colour is written as <stem>.jpg.bin and the normal as <stem>_n.jpg.bin at half the colour's
size, its x and y divided by SceneBuilder.GroundNormalStrength (2.5) and y turned to the game's +v
(Blender's tangent y runs up the image, the game's v down it). The atlas becomes the node's only UV
(TEXCOORD_0) and every face takes one material named <stem>, which GeneratedModels reads as the
texture's name.

Runs inside Blender (bpy); numpy does the composing.
"""

import math
import os

import bpy
import numpy as np

# SceneBuilder.GroundNormalStrength: the shader multiplies a map's x and y by it.
NORMAL_STRENGTH = 2.5
# The relief term's light, in Blender's object frame (Z up, -Y the model's front): high, from the front left.
RELIEF_LIGHT = np.array((-0.35, -0.45, 0.82))


def _linear(srgb):
    return np.where(srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)


def _srgb(lin):
    lin = np.clip(lin, 0.0, 1.0)
    return np.where(lin <= 0.0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - 0.055)


def _pixels(img):
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    return px.reshape(h, w, 4)


def _float_image(name, rgba, data=False):
    h, w, _ = rgba.shape
    img = bpy.data.images.new(name, w, h, alpha=True, float_buffer=True)
    # Before the pixels: a colour space set after them reloads the generated buffer, black.
    if data:
        img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(np.ascontiguousarray(rgba, dtype=np.float32).ravel())
    return img


def load_photo(path):
    """A photo's pixels, (H, W, 3) floats 0..1 as stored (sRGB for a colour map), row 0 at the bottom."""
    img = bpy.data.images.load(path, check_existing=True)
    img.colorspace_settings.name = "Non-Color"
    px = _pixels(img)[:, :, :3].copy()
    bpy.data.images.remove(img)
    return px


def repaint(photo_srgb, tint=(1.0, 1.0, 1.0), paint=None, cover=0.0, gain=1.0):
    """A photo's colour in linear light, tinted, and painted over: the paint takes the photo's
    luminance pattern, and cover is how much of it hides the wood (peeling where the photo is dark)."""
    lin = _linear(photo_srgb) * np.array(tint) * gain
    if paint is None or cover <= 0:
        return lin
    lum = lin @ np.array((0.2126, 0.7152, 0.0722))
    rel = lum / max(float(lum.mean()), 1e-4)
    painted = np.array(_linear(np.array(paint)))[None, None, :] * np.clip(rel, 0.4, 1.4)[:, :, None]
    held = np.clip((rel - 0.35) / 0.4, 0.0, 1.0)[:, :, None] * cover
    return lin * (1 - held) + painted * held


class Photo:
    """One material of the table: its colour (linear, (H, W, 3)) and normal map, tiled every tile metres."""

    def __init__(self, name, colour, normal, tile):
        self.name, self.colour, self.normal, self.tile = name, colour, normal, tile


def material(photo):
    """The bake material: colour and normal through UV0, a grime mask on the emission for the EMIT bake."""
    mat = bpy.data.materials.new(photo.name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.9
    uv = nt.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UV0"
    rgba = np.concatenate([photo.colour, np.ones(photo.colour.shape[:2] + (1,))], axis=2)
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = _float_image(photo.name + "_colour", rgba)
    nt.links.new(uv.outputs["UV"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if photo.normal is not None:
        nrgba = np.concatenate([photo.normal, np.ones(photo.normal.shape[:2] + (1,))], axis=2)
        ntex = nt.nodes.new("ShaderNodeTexImage")
        ntex.image = _float_image(photo.name + "_normal", nrgba, data=True)
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.name = "photo_normal"
        nmap.uv_map = "UV0"
        nt.links.new(uv.outputs["UV"], ntex.inputs["Vector"])
        nt.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    # Grime: 1 at the ground fading out by 1.6 m, broken by a noise, as an emission only the EMIT bake reads.
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geo.outputs["Position"], sep.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeMapRange")
    ramp.inputs["From Min"].default_value = 1.6
    ramp.inputs["From Max"].default_value = 0.0
    nt.links.new(sep.outputs["Z"], ramp.inputs["Value"])
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 0.8
    nt.links.new(geo.outputs["Position"], noise.inputs["Vector"])
    mul = nt.nodes.new("ShaderNodeMath")
    mul.operation = "MULTIPLY"
    nt.links.new(ramp.outputs["Result"], mul.inputs[0])
    nt.links.new(noise.outputs["Fac"], mul.inputs[1])
    nt.links.new(mul.outputs["Value"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 0.0
    return mat


def flip_uv0(obj):
    """city_blender.to_object stores v as 1 - v for the exporter; the bake wants v up the face."""
    layer = obj.data.uv_layers["UV0"]
    for d in layer.data:
        d.uv = (d.uv[0], 1.0 - d.uv[1])


def _select(objs):
    for o in bpy.context.view_layer.objects:
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]


def _unwrap(objs, size, shrink=(), factor=0.3, gap=6.0):
    """Lays every object's faces into one atlas at one texel density, the shrink objects' (a far
    stand-in, seen only past the LOD distance) at factor of it, gap texels between two islands."""
    # A background Blender enters edit mode on the active object only, so the objects' faces are
    # unwrapped as one temporary mesh, loop for loop, and the atlas copied back.
    verts, faces, spans = [], [], []
    for o in objs:
        me = o.data
        base, first = len(verts), sum(len(f) for f in faces)
        verts += [tuple(v.co) for v in me.vertices]
        for p in me.polygons:
            faces.append([base + me.loops[i].vertex_index for i in range(p.loop_start, p.loop_start + p.loop_total)])
        spans.append((o, first, len(me.loops)))
    me = bpy.data.meshes.new("unwrap")
    me.from_pydata(verts, [], faces)
    me.uv_layers.new(name="atlas")
    tmp = bpy.data.objects.new("unwrap", me)
    bpy.context.scene.collection.objects.link(tmp)
    _select([tmp])
    margin = gap / size
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=margin, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    uv = np.empty(len(me.loops) * 2, dtype=np.float32)
    me.uv_layers["atlas"].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    for o, first, count in spans:
        if o in shrink:
            uv[first:first + count] *= factor
    me.uv_layers["atlas"].data.foreach_set("uv", uv.ravel())
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, margin=margin)
    bpy.ops.object.mode_set(mode="OBJECT")
    uv = np.empty(len(me.loops) * 2, dtype=np.float32)
    me.uv_layers["atlas"].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    for o, first, count in spans:
        layer = o.data.uv_layers.new(name="atlas")
        layer.data.foreach_set("uv", np.ascontiguousarray(uv[first:first + count]).ravel())
        o.data.uv_layers.active = layer
        layer.active_render = True
    bpy.data.objects.remove(tmp)
    bpy.data.meshes.remove(me)


def _target(objs, img):
    for o in objs:
        for m in o.data.materials:
            nt = m.node_tree
            node = nt.nodes.get("bake_target") or nt.nodes.new("ShaderNodeTexImage")
            node.name = "bake_target"
            node.image = img
            nt.nodes.active = node


def _bake(groups, everything, img, kind, seen=(), **kw):
    """Bakes kind into img from each group in turn, each seen alone (with the ground and the seen objects)."""
    for i, group in enumerate(groups):
        for o in everything:
            o.hide_render = o not in group and o not in seen and o.name != "bake_ground"
        _target(group, img)
        _select(group)
        bpy.ops.object.bake(type=kind, use_clear=(i == 0), margin=2, target="IMAGE_TEXTURES", **kw)


def _set(objs, key, value):
    for o in objs:
        for m in o.data.materials:
            for n in m.node_tree.nodes:
                if key == "normal" and n.name == "photo_normal":
                    n.inputs["Strength"].default_value = value
                if key == "glow" and n.type == "BSDF_PRINCIPLED":
                    n.inputs["Emission Strength"].default_value = value


def setup(samples=48, ao_distance=3.0):
    scene = bpy.context.scene
    try:
        scene.render.engine = "CYCLES"
    except TypeError as e:
        raise SystemExit("no Cycles in this Blender: %s" % e)
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.seed = 1
    if scene.world is None:
        scene.world = bpy.data.worlds.new("bake")
    scene.world.light_settings.distance = ao_distance
    if "bake_ground" not in bpy.data.objects:
        me = bpy.data.meshes.new("bake_ground")
        me.from_pydata([(-400, -400, -0.02), (400, -400, -0.02), (400, 400, -0.02), (-400, 400, -0.02)], [], [(0, 1, 2, 3)])
        scene.collection.objects.link(bpy.data.objects.new("bake_ground", me))


def _dilate(rgb, mask, steps=24):
    """Pushes each covered texel's colour into the empty texels round it, so mips never reach the background."""
    rgb, mask = rgb.copy(), mask.copy()
    for _ in range(steps):
        if mask.all():
            break
        acc = np.zeros_like(rgb)
        cnt = np.zeros(mask.shape)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            m = np.roll(mask, (dy, dx), axis=(0, 1))
            acc += np.roll(rgb * mask[:, :, None], (dy, dx), axis=(0, 1))
            cnt += m
        grow = (~mask) & (cnt > 0)
        rgb[grow] = acc[grow] / cnt[grow][:, None]
        mask = mask | grow
    rgb[~mask] = rgb[mask].mean(axis=0) if mask.any() else 0.5
    return rgb


def _write_jpeg(path, srgb, quality):
    """Writes (H, W, 3) sRGB 0..1, row 0 at the bottom (Blender's order), as a JPEG at path."""
    h, w, _ = srgb.shape
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False)
    rgba = np.concatenate([srgb, np.ones((h, w, 1))], axis=2)
    img.pixels.foreach_set(np.ascontiguousarray(rgba, dtype=np.float32).ravel())
    tmp = path + ".tmp.jpg"
    img.file_format = "JPEG"
    img.save(filepath=tmp, quality=quality)
    bpy.data.images.remove(img)
    with open(tmp, "rb") as f:
        data = f.read()
    os.remove(tmp)
    # Blender writes an APP1 block and an ICC profile that Godot's JPEG loader refuses; they carry nothing we use.
    out, i = bytearray(data[:2]), 2
    while data[i + 1] != 0xDA:
        length = int.from_bytes(data[i + 2:i + 4], "big")
        if data[i + 1] not in (0xE1, 0xE2):
            out += data[i:i + 2 + length]
        i += 2 + length
    out += data[i:]
    with open(path, "wb") as f:
        f.write(out)


def bake(stem, groups, size, out_dir, everything, look, normal=True, quality=88, shrink=(), seen=(), gap=6.0):
    """Bakes the objects of groups (lists seen together) into one atlas of size texels and writes
    <stem>.jpg.bin (and <stem>_n.jpg.bin when normal). look(albedo, ao, grime, relief) composes the
    linear colour. The seen objects only cast occlusion. Returns the atlas material, which every face of the groups now wears."""
    objs = [o for g in groups for o in g]
    _unwrap(objs, size, shrink, gap=gap)
    imgs = {k: bpy.data.images.new("%s_%s" % (stem, k), size, size, alpha=True, float_buffer=True)
            for k in ("albedo", "ao", "grime", "tangent", "object", "flat")}
    for img in imgs.values():
        img.colorspace_settings.name = "Non-Color"
    scene = bpy.context.scene
    keep = scene.cycles.samples
    scene.cycles.samples = 1
    _bake(groups, everything, imgs["albedo"], "DIFFUSE", pass_filter={"COLOR"})
    _set(objs, "glow", 1.0)
    _bake(groups, everything, imgs["grime"], "EMIT")
    _set(objs, "glow", 0.0)
    _bake(groups, everything, imgs["tangent"], "NORMAL", normal_space="TANGENT")
    _bake(groups, everything, imgs["object"], "NORMAL", normal_space="OBJECT")
    _set(objs, "normal", 0.0)
    _bake(groups, everything, imgs["flat"], "NORMAL", normal_space="OBJECT")
    _set(objs, "normal", 1.0)
    scene.cycles.samples = keep
    _bake(groups, everything, imgs["ao"], "AO", seen=seen)
    for o in everything:
        o.hide_render = False

    px = {k: _pixels(v) for k, v in imgs.items()}
    mask = px["albedo"][:, :, 3] > 0.5
    albedo = px["albedo"][:, :, :3]
    ao = px["ao"][:, :, 0]
    grime = px["grime"][:, :, 0]
    relief = ((px["object"][:, :, :3] - px["flat"][:, :, :3]) * 2.0) @ RELIEF_LIGHT
    colour = _dilate(look(albedo, ao, grime, relief), mask)
    _write_jpeg(os.path.join(out_dir, stem + ".jpg.bin"), _srgb(colour), quality)
    if normal:
        n = px["tangent"][:, :, :3] * 2.0 - 1.0
        n[:, :, 1] = -n[:, :, 1]
        n[:, :, :2] /= NORMAL_STRENGTH
        n /= np.linalg.norm(n, axis=2, keepdims=True) + 1e-6
        n[~mask] = (0.0, 0.0, 1.0)
        h = size // 2
        n = n.reshape(h, 2, h, 2, 3).mean(axis=(1, 3))
        n /= np.linalg.norm(n, axis=2, keepdims=True) + 1e-6
        _write_jpeg(os.path.join(out_dir, stem + "_n.jpg.bin"), n * 0.5 + 0.5, 92)
    for img in imgs.values():
        bpy.data.images.remove(img)

    # The drawn material: the written atlas on the atlas UV, the only UV left.
    atlas = bpy.data.images.load(os.path.join(out_dir, stem + ".jpg.bin"))
    mat = bpy.data.materials.new(stem)
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.95
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = atlas
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    for o in objs:
        me = o.data
        for name in [l.name for l in me.uv_layers if l.name != "atlas"]:
            me.uv_layers.remove(me.uv_layers[name])
        me.materials.clear()
        me.materials.append(mat)
        for p in me.polygons:
            p.material_index = 0
    return mat
