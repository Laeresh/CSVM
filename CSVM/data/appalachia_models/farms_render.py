"""The contact-sheet cells of the farms, lumber camp and hideout, under appalachia_render.py's hazy
afternoon.

Cells: <model>__intact.png, __wreck.png (where the file holds a wreck) and __far.png for each file;
farmstead.png, lumber_camp.png and hideout.png (each group at its farms.py offsets). The hideout
stands the Plains' tents and crates from plains_models/models, untextured, and the Balmoral's front
outline under the plane shelter.
"""

import os
import shutil
import tempfile

import bpy

import appalachia_render as R
import setpieces_render as S

PLAINS = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "plains_models", "models")


def _plains(model):
    """A Plains model's near0 objects, imported from its .glb.bin, its materials a flat canvas grey."""
    tmp = tempfile.mkdtemp()
    path = os.path.join(tmp, model + ".glb")
    shutil.copy(os.path.join(PLAINS, model + ".glb.bin"), path)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    shutil.rmtree(tmp, ignore_errors=True)
    new = [o for o in bpy.data.objects if o not in before]
    keep = [o for o in new if o.type == "MESH" and o.name.split(".")[0] == "near0"]
    for o in new:
        if o not in keep:
            bpy.data.objects.remove(o)
    for o in keep:
        o.parent = None
        for slot in o.material_slots:
            m = slot.material
            if m and m.use_nodes:
                bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
                if bsdf:
                    bsdf.inputs["Base Color"].default_value = (0.42, 0.38, 0.28, 1)
    return keep


def render_all(built, out_dir, materials, groups, plains):
    os.makedirs(out_dir, exist_ok=True)
    scene, cam = R._setup()
    cam.data.clip_end = 20000
    for mat in bpy.data.materials:
        mat.use_backface_culling = True
    keep = {"ground", "sun", "cam"}
    everything = [o for o in bpy.context.scene.objects if o.name not in keep]
    role = {f: {r: [o for o in objs if R._role(o) == r or (r == "debris" and R._role(o).startswith("debris"))]
                for r in ("near0", "far", "wreck_near0", "wreck_far", "debris")} for f, objs in built.items()}
    for f in built:
        near = role[f]["near0"]
        wreck = role[f]["wreck_near0"] + role[f]["debris"]
        frame = R._bounds(near + wreck) if wreck else R._bounds(near)
        R._aim(cam, frame, 35, 20, fill=0.8)
        R._shot(scene, os.path.join(out_dir, f + "__intact.png"), everything, near)
        R._shot(scene, os.path.join(out_dir, f + "__far.png"), everything, role[f]["far"])
        if wreck:
            R._shot(scene, os.path.join(out_dir, f + "__wreck.png"), everything, wreck)

    for name, parts in groups.items():
        if not all(p in built for p in parts):
            continue
        show = []
        for p, (x, z) in parts.items():
            show += R._copies(role[p]["near0"], (x, -z, 0), 0)
        if name == "hideout":
            for p, (x, z) in plains.items():
                for o in _plains(p):
                    o.location = (x + o.location.x, -z + o.location.y, o.location.z)
                    show.append(o)
            sx, sz = parts["plane_shelter"]
            # The Balmoral on the ground (the outline's floor 2.4 m under its wing), its nose under the front truss.
            show.append(S.outline("balmoral", (sx, -(sz + 9.0), 2.4)))
        everything += show
        bpy.context.view_layer.update()
        R._aim(cam, R._bounds(show), 30, 24, fill=0.6)
        R._shot(scene, os.path.join(out_dir, name + ".png"), everything, show)
        if name == "hideout":
            # Into the shelter from the front, the outline under its truss.
            lo, hi = R._bounds(role["plane_shelter"]["near0"])
            lo.x += sx
            hi.x += sx
            lo.y -= sz
            hi.y -= sz
            R._aim(cam, (lo, hi), 0, 6, fill=0.75)
            R._shot(scene, os.path.join(out_dir, "hideout_shelter.png"), everything, show)
