"""The montage cells of the farm-town models: each model standing, derelict and wrecked, the
fly-through barn end on with a plane-sized gauge in its passage, a farmstead group and a town row.

Eevee under a neutral sky light and a soft sun, over a flat dusty ground. Cells are named
<model>__intact.png, <model>__derelict.png, <model>__wreck.png; analysis/plains-models/montage.py
lays them out with their labels.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

W, H = 640, 480
LENS = 50.0


def _setup():
    scene = bpy.context.scene
    world = bpy.data.worlds.new("sky")
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.62, 0.66, 0.72, 1)
    bg.inputs["Strength"].default_value = 0.8
    scene.world = world
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 2.2
    sun.data.angle = math.radians(3)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    scene.collection.objects.link(sun)
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=1500)
    me = bpy.data.meshes.new("ground")
    bm.to_mesh(me)
    bm.free()
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    bsdf = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.30, 0.27, 0.21, 1)
    bsdf.inputs["Roughness"].default_value = 1.0
    me.materials.append(gm)
    scene.collection.objects.link(bpy.data.objects.new("ground", me))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = LENS
    cam.data.clip_end = 5000
    scene.collection.objects.link(cam)
    scene.camera = cam
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 32
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = W, H
    return scene, cam


def _bounds(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def _aim(cam, bounds, az, el, fill=1.0):
    """Frames the bounds from azimuth az (degrees from the front, -Y, toward +X) and elevation el."""
    lo, hi = bounds
    centre = (lo + hi) / 2
    radius = (hi - lo).length / 2
    sx = cam.data.sensor_width
    vfov = 2 * math.atan(sx * H / W / 2 / cam.data.lens)
    dist = radius / math.sin(vfov / 2) * fill
    a, e = math.radians(az), math.radians(el)
    d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
    cam.location = centre + d * dist
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()


def _shot(scene, path, everything, show):
    for o in everything:
        o.hide_render = o not in show
    scene.render.filepath = os.path.abspath(path)
    bpy.ops.render.render(write_still=True)


def _role(o):
    return o.name.split("|", 1)[1]


def _gauge(span, height, length, y):
    """A plain plane-sized gauge: wing, fuselage and fin, bright orange."""
    bm = bmesh.new()
    for (sx, sy, sz), (cx, cy, cz) in (((span, 2.0, 0.3), (0, 0, 0)), ((1.2, length, 1.2), (0, 0, 0)),
                                       ((0.15, 1.6, height - 0.6), (0, length / 2 - 0.8, (height - 0.6) / 2))):
        r = bmesh.ops.create_cube(bm, size=1.0)
        for v in r["verts"]:
            v.co = Vector((v.co.x * sx + cx, v.co.y * sy + cy, v.co.z * sz + cz))
    me = bpy.data.meshes.new("gauge")
    bm.to_mesh(me)
    bm.free()
    m = bpy.data.materials.new("gauge")
    m.use_nodes = True
    next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.9, 0.35, 0.05, 1)
    me.materials.append(m)
    o = bpy.data.objects.new("gauge", me)
    o.location = (0, 0, y)
    bpy.context.scene.collection.objects.link(o)
    return o


# The Warhawk's span, height and length off planes.zbd, the widest airframe but the Balmoral bomber.
def render_all(built, out_dir, passage_w, passage_h, gauge=(21.92, 5.71, 16.44)):
    os.makedirs(out_dir, exist_ok=True)
    scene, cam = _setup()
    everything = [o for objs in built.values() for o in objs]
    near = {f: [o for o in objs if _role(o) in ("near0", "turret0", "gun0")] for f, objs in built.items()}
    wreck = {f: [o for o in objs if _role(o) == "wreck_near0" or _role(o).startswith("debris")] for f, objs in built.items()}
    for f in built:
        base = f[:-len("_derelict")] if f.endswith("_derelict") else f
        frame = _bounds(near[base] + wreck[base])
        _aim(cam, frame, 35, 22, fill=0.78)
        if f.endswith("_derelict"):
            _shot(scene, os.path.join(out_dir, base + "__derelict.png"), everything, near[f])
        else:
            _shot(scene, os.path.join(out_dir, f + "__intact.png"), everything, near[f])
            _shot(scene, os.path.join(out_dir, f + "__wreck.png"), everything, wreck[f])
            if f + "_derelict" in built:
                # What C6 shows when the derelict variant dies: this wreck on the derelict twins.
                kept = [(s, s.material) for o in wreck[f] for s in o.material_slots]
                for s, m in kept:
                    stem, dot, rest = m.name.partition(".")
                    twin = bpy.data.materials.get(stem + "_derelict" + dot + rest)
                    if twin:
                        s.material = twin
                _shot(scene, os.path.join(out_dir, f + "__derelict_wreck.png"), everything, wreck[f])
                for s, m in kept:
                    s.material = m
    if "big_barn" in built:
        g = _gauge(*gauge, y=passage_h / 2)
        everything.append(g)
        _aim(cam, _bounds(near["big_barn"]), 0, 3, fill=0.75)
        _shot(scene, os.path.join(out_dir, "big_barn__endon.png"), everything, near["big_barn"] + [g])
        _aim(cam, _bounds(near["big_barn"]), 28, 9, fill=0.9)
        _shot(scene, os.path.join(out_dir, "big_barn__gauge.png"), everything, near["big_barn"] + [g])
    farm = [("house", (0, 0), 0), ("barn", (30, 16), 90), ("windmill", (11, -8), 0), ("grain_bin", (27, -12), 0)]
    if all(f in built for f, _, _ in farm):
        show = []
        for f, (x, y), rz in farm:
            for o in built[f]:
                o.location = (x, y, 0)
                o.rotation_euler = (0, 0, math.radians(rz))
            show += near[f]
        # A row of three bins, as D7 stands them: copies of the one bin model.
        for dx in (7.0, 14.0):
            c = near["grain_bin"][0].copy()
            c.location = (27 + dx, -12, 0)
            scene.collection.objects.link(c)
            everything.append(c)
            show.append(c)
        bpy.context.view_layer.update()
        _aim(cam, _bounds(show), 22, 13, fill=0.85)
        _shot(scene, os.path.join(out_dir, "group_farmstead.png"), everything, show)
    town = [("store_a", (0, 0)), ("store_b", (9, 0)), ("store_c", (19, 0)), ("town_house_a", (31, 0)),
            ("town_house_b", (43, 0)), ("elevator_timber", (-15, 9)), ("elevator_concrete", (-33, 14))]
    if all(f in built for f, _ in town):
        show = []
        for f, (x, y) in town:
            for o in built[f]:
                o.location = (x, y, 0)
                o.rotation_euler = (0, 0, 0)
            show += near[f]
        bpy.context.view_layer.update()
        _aim(cam, _bounds(show), -38, 9, fill=0.8)
        _shot(scene, os.path.join(out_dir, "group_town.png"), everything, show)
