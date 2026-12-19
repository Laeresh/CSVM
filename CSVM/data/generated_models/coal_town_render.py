"""The contact-sheet cells of the coal-town models, under a hazy early-autumn afternoon: a low warm
sun, a pale blue-grey sky and a thin haze, over olive-brown ground.

Cells: <model>__intact.png, __wreck.png and __far.png (the stand-in, framed as the intact model);
materials.png (every bake material on a tile, in MATS order, five to a row); row_houses.png (ten
company houses in a row, the three paints mixed); tipple_hoppers.png (the tipple with loaded and
empty hoppers on its three tracks and the engine beside them); mine.png (the mine's three parts at
their offsets with the same cars); train.png (the locomotive, hoppers, a boxcar and the
caboose coupled on one track). analysis/appalachia-models/sheet.py lays them out with labels.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

W, H = 800, 560
# The moving parts' node names, without their numbers.
MOVING = ("truck", "axle", "rods", "main", "head")
LENS = 50.0


def _setup():
    scene = bpy.context.scene
    world = bpy.data.worlds.new("haze")
    world.use_nodes = True
    nt = world.node_tree
    bg = next(n for n in nt.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.58, 0.62, 0.68, 1)
    bg.inputs["Strength"].default_value = 0.9
    scene.world = world
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 2.6
    sun.data.color = (1.0, 0.90, 0.76)
    sun.data.angle = math.radians(4)
    sun.rotation_euler = (math.radians(56), 0, math.radians(-40))
    scene.collection.objects.link(sun)
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=3000)
    me = bpy.data.meshes.new("ground")
    bm.to_mesh(me)
    bm.free()
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    bsdf = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.16, 0.15, 0.09, 1)
    bsdf.inputs["Roughness"].default_value = 1.0
    me.materials.append(gm)
    scene.collection.objects.link(bpy.data.objects.new("ground", me))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = LENS
    cam.data.clip_end = 8000
    scene.collection.objects.link(cam)
    scene.camera = cam
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 32
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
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
    vfov = 2 * math.atan(cam.data.sensor_width * H / W / 2 / cam.data.lens)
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
    """The file node an object writes; a moving part (truck0, axle0, rods0) draws with near0."""
    r = o.name.split("|", 1)[1]
    return "near0" if r.rstrip("0123456789") in MOVING else r


def _copies(objs, at, rz):
    out = []
    for o in objs:
        c = o.copy()
        c.location = at
        c.rotation_euler = (0, 0, math.radians(rz))
        bpy.context.scene.collection.objects.link(c)
        out.append(c)
    return out


def render_all(built, out_dir, materials=(), mine=None, tracks=()):
    os.makedirs(out_dir, exist_ok=True)
    scene, cam = _setup()
    everything = [o for objs in built.values() for o in objs] + [o for o in bpy.data.objects if o.name == "bake_ground"]
    role = {f: {r: [o for o in objs if _role(o) == r or (r == "debris" and _role(o).startswith("debris"))]
                for r in ("near0", "far", "wreck_near0", "wreck_far", "debris")} for f, objs in built.items()}
    for f in built:
        near = role[f]["near0"]
        wreck = role[f]["wreck_near0"] + role[f]["debris"]
        frame = _bounds(near + wreck) if wreck else _bounds(near)
        _aim(cam, frame, 35, 20, fill=0.8)
        _shot(scene, os.path.join(out_dir, f + "__intact.png"), everything, near)
        _shot(scene, os.path.join(out_dir, f + "__far.png"), everything, role[f]["far"])
        if wreck:
            _shot(scene, os.path.join(out_dir, f + "__wreck.png"), everything, wreck)

    if materials:
        tiles = []
        for i, mat in enumerate(materials):
            me = bpy.data.meshes.new("tile%d" % i)
            x, y = (i % 5) * 2.4, -(i // 5) * 2.4
            me.from_pydata([(x, y, 0.01), (x + 2, y, 0.01), (x + 2, y + 2, 0.01), (x, y + 2, 0.01)], [], [(0, 1, 2, 3)])
            uv = me.uv_layers.new(name="UV0")
            for k, d in enumerate(uv.data):
                d.uv = [(0, 0), (1, 0), (1, 1), (0, 1)][k]
            me.materials.append(mat)
            o = bpy.data.objects.new("tile%d" % i, me)
            scene.collection.objects.link(o)
            tiles.append(o)
        everything += tiles
        lo, hi = _bounds(tiles)
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = max(hi.x - lo.x, hi.y - lo.y) * 1.04
        cam.location = ((lo + hi) / 2).to_tuple()[:2] + (50,)
        cam.rotation_euler = (0, 0, 0)
        keep = scene.render.resolution_x, scene.render.resolution_y
        scene.render.resolution_x, scene.render.resolution_y = 1000, int(1000 * (hi.y - lo.y) / (hi.x - lo.x))
        _shot(scene, os.path.join(out_dir, "materials.png"), everything, tiles)
        scene.render.resolution_x, scene.render.resolution_y = keep
        cam.data.type = "PERSP"

    houses = [f for f in ("company_house", "company_house_2", "company_house_3") if f in built]
    if houses:
        show = []
        for i in range(10):
            f = houses[(i * 7 + i // 3) % len(houses)]
            show += _copies(role[f]["near0"], (i * 11.5, (i % 3) * 0.6, (i % 4) * 0.15), 0)
        everything += show
        bpy.context.view_layer.update()
        _aim(cam, _bounds(show), -30, 14, fill=0.62)
        _shot(scene, os.path.join(out_dir, "row_houses.png"), everything, show)

    parts = [p for p in (mine or {}) if p in built]
    if parts and "hopper_loaded" in built and "hopper_empty" in built and "locomotive" in built:
        show, cars = [], []
        for p in parts:
            x, z = mine[p]
            show += _copies(role[p]["near0"], (x, -z, 0), 0)
        for j, z in enumerate(tracks):
            for i, x in enumerate((-15.5, -4.9, 5.7, 16.3)):
                f = "hopper_loaded" if (i + j) % 2 == 0 else "hopper_empty"
                cars += _copies(role[f]["near0"], (x, -z, 0.35), 0)
        cars += _copies(role["locomotive"]["near0"], (38.0, -tracks[1], 0.35), 0)
        show += cars
        everything += show
        bpy.context.view_layer.update()
        _aim(cam, _bounds(cars), 62, 12, fill=1.3)
        _shot(scene, os.path.join(out_dir, "tipple_hoppers.png"), everything, show)
        _aim(cam, _bounds(show), 35, 22, fill=0.62)
        _shot(scene, os.path.join(out_dir, "mine.png"), everything, show)
    train = [("locomotive", 24.0), ("hopper_loaded", 11.0), ("hopper_loaded", 11.0), ("hopper_empty", 11.0),
             ("boxcar", 13.0), ("caboose", 10.0)]
    if all(f in built for f, _ in train):
        show, x, last = [], 0.0, 0.0
        for f, length in train:
            x -= (last + length) / 2
            last = length
            show += _copies(role[f]["near0"], (x, 0, 0.35), 0)
        everything += show
        bpy.context.view_layer.update()
        _aim(cam, _bounds(show), 24, 9, fill=0.75)
        _shot(scene, os.path.join(out_dir, "train.png"), everything, show)
