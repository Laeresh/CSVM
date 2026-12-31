"""The contact-sheet cells of the set pieces, under coal_town_render.py's hazy afternoon.

Cells: <model>__intact.png and __far.png for every file, __wreck.png for each works model;
viaduct20.png and viaduct30.png (B6's 400 m at 20 and 30 m over the water, the Balmoral's front
outline in the middle arch); bore.png and bore_small.png (a tunnel mouth seen down the bore with the
outline at the plane's height); dam.png (a 300 m dam 40 m deep with its works). The assemblies
follow CSVM/src/Mech3/Generated/SetPieceKit.cs for level ground; keep the two in step.
"""

import math
import os

import bpy
from mathutils import Vector

import coal_town_render as R

PITCH, SPRING, ABUT_BACK, SEG, PORTAL_DEPTH, MOD = 45.0, 23.0, 26.0, 24.0, 16.0, 15.0
PIERS, BLOCKS, SPILLS = (4, 8, 12, 16, 20, 24, 28, 32), (10, 20, 30, 40, 50), (30, 40, 50)
BALMORAL = (27.2, 9.37)


def _fit(heights, need):
    return next((h for h in heights if h >= need), heights[-1])


def viaduct(h):
    """SetPieceKit.Viaduct over level ground h under the formation, the river 3 m deeper in the middle 130 m."""
    bays = int((400 - 2 * ABUT_BACK) / PITCH)
    first = 0.5 * (400 - bays * PITCH)
    out = [("viaduct_abutment", first, 0, 0, 0), ("viaduct_abutment", first + bays * PITCH, 0, 0, 180)]
    out += [("viaduct_bay", first + (j + 0.5) * PITCH, 0, 0, 0) for j in range(bays)]
    for k in range(1, bays):
        at = first + k * PITCH
        depth = h + 3 if abs(at - 200) < 65 else h
        if depth - SPRING > 0:
            p = _fit(PIERS, depth - SPRING)
            out.append(("viaduct_pier_%d" % p, at, 0, -SPRING - p, 0))
        if depth > h - 1 + 0.5:
            out.append(("viaduct_starling", at, 0, -(h - 1) - 6, 0))
    out += [("signal_box", first - 30, 13, None, 0), ("water_tower", first - 64, -15, None, 0)]
    return out


def tunnel(length, small):
    b = "_small" if small else ""
    n = int((length - 2 * PORTAL_DEPTH) / SEG)
    first = 0.5 * (length - 2 * PORTAL_DEPTH - n * SEG)
    out = [("tunnel_portal" + b, first, 0, 0, 0), ("tunnel_portal" + b, length - first, 0, 0, 180)]
    mouths = min(2, n // 2)
    if mouths > 0:
        out.append(("tunnel_lining_mouth" + b, first + PORTAL_DEPTH, 0, 0, 0))
    if mouths > 1:
        out.append(("tunnel_lining_mouth" + b, length - first - PORTAL_DEPTH, 0, 0, 180))
    out += [("tunnel_lining" + b, first + PORTAL_DEPTH + j * SEG, 0, 0, 0) for j in range(2 * min(mouths, 1), n - 2 * max(mouths - 1, 0))]
    aside = (30 if small else 50) + 8
    out += [("tool_house", first - 40, aside, None, 0), ("tie_stack", first - 58, aside, None, 0), ("vent_house", first + PORTAL_DEPTH + 30, -aside, None, 0)]
    return out


def dam(crest, depth):
    """SetPieceKit.Dam with one depth all along: the spillway in the middle."""
    n = int(crest / MOD)
    first = 0.5 * (crest - n * MOD)
    bays = 4
    spill = (n - bays) // 2
    out = [("dam_abutment", first + 0.5 * MOD, 0, 0, 0), ("dam_abutment", first + (n - 0.5) * MOD, 0, 0, 180)]
    for i in range(1, n - 1):
        at = first + (i + 0.5) * MOD
        kind = "dam_spillway_%d" % _fit(SPILLS, depth) if spill <= i < spill + bays else "dam_block_%d" % _fit(BLOCKS, depth)
        out.append((kind, at, 0, 0, 0))
    out.append(("dam_intake", first + (spill - 0.5) * MOD, 0, 0, 0))
    # The powerhouse beside the basin on the intake's side.
    mid = first + spill * MOD - 27
    toe = 7.0 + 0.75 * max(depth - 4.0, 0.0)
    out += [("hydro_powerhouse", mid, toe + 4, None, 0), ("transformer_yard", mid - 52, toe + 34, None, 0),
            ("pylon", mid - 52, toe + 110, None, 90), ("pylon", mid - 52, toe + 290, None, 90)]
    return out


def _stand(role, pieces, datum, centre=0.0):
    """Copies of each piece's near mesh: along x, across toward -y (gamez +z), on the datum or the ground."""
    show = []
    for model, along, across, y, heading in pieces:
        if model not in role:
            continue
        z = 0.0 if y is None else datum + y
        show += R._copies(role[model]["near0"] + role[model]["unlit0"], (along - centre, -across, z), -heading)
    return show


def _flat(name, quads, colour):
    """A flat emissive outline from quads, each four points."""
    me = bpy.data.meshes.new(name)
    verts, faces = [], []
    for q in quads:
        faces.append(tuple(range(len(verts), len(verts) + 4)))
        verts += q
    me.from_pydata(verts, [], faces)
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = colour
    em.inputs["Strength"].default_value = 3.0
    nt.links.new(em.outputs[0], out.inputs[0])
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def outline(name, at, along_y=False):
    """The Balmoral seen from the front, its wing at `at`: a span bar, the fuselage, the fin and the floats' struts.
    Drawn in the x-z plane, or the y-z plane where the plane flies along x."""
    span, tall = BALMORAL
    x0, y0, z0 = at
    w = 0.6

    def p(u, v):
        return (x0, y0 + u, z0 + v) if along_y else (x0 + u, y0, z0 + v)

    def rect(u0, u1, v0, v1):
        return [p(u0, v0), p(u1, v0), p(u1, v1), p(u0, v1)]

    quads = [rect(-span / 2, span / 2, -w / 2, w / 2), rect(-1.6, 1.6, -2.4, 2.0), rect(-0.3, 0.3, 2.0, tall - 2.4),
             rect(-4.5, 4.5, 4.6, 5.1)]
    # The outline's frame: the span's ends and the top, a hairline box.
    for u0, u1, v0, v1 in ((-span / 2, -span / 2 + 0.15, -2.4, tall - 2.4), (span / 2 - 0.15, span / 2, -2.4, tall - 2.4),
                           (-span / 2, span / 2, tall - 2.55, tall - 2.4), (-span / 2, span / 2, -2.4, -2.25)):
        quads.append(rect(u0, u1, v0, v1))
    return _flat(name, quads, (1.0, 0.12, 0.05, 1))


def water(name, x0, x1, y0, y1, z):
    return _flat(name, [[(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)]], (0.05, 0.09, 0.1, 1))


def render_all(built, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    scene, cam = R._setup()
    cam.data.clip_end = 20000
    # The game culls back faces, so the cells do too: a face wound inward shows as a hole.
    for mat in bpy.data.materials:
        mat.use_backface_culling = True
    keep = {"ground", "sun", "cam"}
    everything = [o for o in bpy.context.scene.objects if o.name not in keep]
    role = {f: {r: [o for o in objs if R._role(o) == r or (r == "debris" and R._role(o).startswith("debris"))]
                for r in ("near0", "far", "unlit0", "wreck_near0", "wreck_far", "debris")} for f, objs in built.items()}
    for f, objs in built.items():
        near = role[f]["near0"] + role[f]["unlit0"]
        wreck = role[f]["wreck_near0"] + role[f]["debris"]
        # A kit piece hangs from its formation or crest: lift it onto the ground for its own cells.
        lift = -R._bounds(near)[0].z
        for o in objs:
            o.location.z += lift
        bpy.context.view_layer.update()
        frame = R._bounds(near + wreck) if wreck else R._bounds(near)
        # A portal or a viaduct abutment faces -X: seen from its front.
        R._aim(cam, frame, -55 if f.startswith(("tunnel_portal", "viaduct_abutment")) else 35, 20, fill=0.8)
        R._shot(scene, os.path.join(out_dir, f + "__intact.png"), everything, near)
        R._shot(scene, os.path.join(out_dir, f + "__far.png"), everything, role[f]["far"])
        if wreck:
            R._shot(scene, os.path.join(out_dir, f + "__wreck.png"), everything, wreck)
        for o in objs:
            o.location.z -= lift
    bpy.context.view_layer.update()

    def shot(name, show, az, el, fill, frame=None):
        everything.extend(show)
        bpy.context.view_layer.update()
        R._aim(cam, frame or R._bounds(show), az, el, fill=fill)
        R._shot(scene, os.path.join(out_dir, name + ".png"), everything, show)

    if "viaduct_bay" in role and "viaduct_abutment" in role:
        for h in (20, 30):
            show = _stand(role, viaduct(h), h, centre=200)
            show.append(water("water%d" % h, -65, 65, -40, 40, 1.0))
            # The middle arch's opening centred over x = 22.5 - 200 + first; its wing 6 m over the water.
            show.append(outline("balmoral%d" % h, (-200 + 42.5 + 3.5 * PITCH, -6.0, 7.0)))
            shot("viaduct%d" % h, show, 8, 6, 0.62)
    for small in (False, True):
        b = "_small" if small else ""
        if "tunnel_portal" + b in role:
            show = _stand(role, tunnel(132, small), 0.0)
            show.append(outline("bore_plane" + b, (-6.0, 0.0, 6.0), along_y=True))
            # The first portal's face stands at x = 2 (132 m: four segments and 2 m of cutting each end).
            shot("bore" + b, show, -90, 4, 0.62, frame=(Vector((0, -30, 0)), Vector((4, 30, 30))))
    if "dam_block_40" in role:
        pieces = dam(300, 40)
        body = _stand(role, [p for p in pieces if p[0].startswith("dam_")], 40.0, centre=150)
        works = _stand(role, [p for p in pieces if not p[0].startswith("dam_")], 40.0, centre=150)
        lake = water("lake", -150, 150, 2, 300, 37.0)
        everything.extend(body)
        bpy.context.view_layer.update()
        lo, hi = R._bounds(body)
        # Framed on the dam and the powerhouse at its toe; the pylons run on out of the cell.
        shot("dam", body + works + [lake], 24, 16, 0.75, frame=(lo - Vector((0, 90, 0)), hi))
