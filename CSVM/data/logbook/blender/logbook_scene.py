"""Builds the career logbook's lamp-lit scene and renders its art slots (PLAN-career-logbook E51).

Run headless through scripts/RenderLogbookArt.ps1. Every object is built here from primitives and
procedural materials: no image is read, so no original-game picture can enter a render.

The scene is laid out in the 1067x600 authored space, one Blender unit per 100 authored pixels,
y running down the screen as -Y. Each slot's objects sit at the screen place the board draws them
(the open log's boards and pages at the chrome's LogX/LogY), so the lamp lights the spread as one.
A slot renders alone under an orthographic camera fitted to its frame from slots.json, at the
file's scale, on a transparent ground whose shadow catcher keeps the object's drop shadow.

Arguments after --: --out <folder> [--json <slots.json, else the one in --out>] [--slots a,b,c]
[--samples N] [--threads N] [--blend <path to save the built scene, before any render>].
"""

import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils import noise as mnoise

S = 0.01  # Blender units per authored pixel.

# The slots this script draws: every slot in slots.json.
SLOTS = ["table", "log_board_left", "log_board_right", "page_left", "page_right", "cover",
         "tab_plate", "plaque", "note", "watch_case", "watch_face", "watch_hand", "shelf", "ribbon",
         "spine", "leaf", "rail", "telegram", "string_tag", "port_pin", "sortie_sheet", "sortie_title",
         "sortie_roll", "pin_objective", "pin_threat", "stamp_met", "stamp_missed", "orders_slip", "clipboard",
         "clipboard_clip", "sheet_blank", "sheet_chit", "blueprint", "slot_pin", "swatch_frame",
         "zeppelin_cutaway", "zeppelin_highlight", "wall", "log_open", "leaf_turn", "sheet_flip"]

# Slots whose frames are built one by one at the same place and rendered apart, then laid left to right in one
# file, so every frame takes the same light. The tab plate's two frames stand side by side in one render instead.
FRAMED = {"spine": 2, "port_pin": 4, "slot_pin": 2, "zeppelin_highlight": 9}

# The strips: one rig posed for each frame and rendered apart, its frames laid left to right as a framed slot's.
# Frame k of n is the pose at (k + 1) / (n + 1) of the motion's time, eased by the strip's CSS cubic-bezier
# (LogbookMotion's), so the board's still art stands for both ends and the game plays the frames evenly in time.
# A strip that holds its end uses (k + 1) / n instead: its last frame is the end, which the board keeps showing (the
# turned-up sheet over the clip).
STRIPS = {"log_open", "leaf_turn", "sheet_flip"}
HOLDS_END = {"sheet_flip"}
EASE = {"log_open": (0.45, 0.0, 0.2, 1.0), "leaf_turn": (0.42, 0.0, 0.58, 1.0), "sheet_flip": (0.42, 0.0, 0.58, 1.0)}


def eased(p, x1, y1, x2, y2):
    """CSS's cubic-bezier at p, as LogbookMotion.Ease solves it: the curve's parameter whose x is p, by halving."""
    if p <= 0.0 or p >= 1.0:
        return min(1.0, max(0.0, p))

    def at(t, a, b):
        return 3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t
    low, high = 0.0, 1.0
    for _ in range(24):
        mid = (low + high) / 2
        low, high = (mid, high) if at(mid, x1, x2) < p else (low, mid)
    return at((low + high) / 2, y1, y2)

# Strips seen in perspective from CAMERA_HEIGHT px over (x, y): the table's plane maps as the still art's
# orthographic view does, and whatever rises from it looms toward the eye.
PERSPECTIVE = {"log_open": (533.5, 326.0), "leaf_turn": (533.5, 326.0), "sheet_flip": (838.6, 304.0)}
CAMERA_HEIGHT = 3000.0

# Each slot's frame top left on the screen, in authored pixels. The boards and pages are the chrome's
# (CareerLogbookChrome: LogX 124.5, LogY 79, the 42 board margin, the pages at LogX+17 and LogX+409).
ORIGIN = {
    "table": (0.0, 0.0),
    "log_board_left": (82.5, 37.0),
    "log_board_right": (491.5, 37.0),
    "page_left": (141.5, 95.0),
    "page_right": (533.5, 95.0),
    "cover": (860.0, 380.0),
    "tab_plate": (160.0, 6.0),
    "plaque": (420.0, 520.0),
    "note": (40.0, 70.0),
    "watch_case": (40.0, 300.0),
    "watch_face": (61.0, 351.0),
    "watch_hand": (94.0, 356.0),
    # The roster's bookshelf (CareerRosterShelf: the spines' feet at y 470), and the ribbon under the
    # first of nine spines, two thirds along its foot.
    "shelf": (40.0, 24.0),
    "ribbon": (135.5, 462.0),
    # The first spine on the shelf.
    "spine": (84.0, 64.0),
    "leaf": (519.5, 81.0),
    "rail": (0.0, 0.0),
    # The Chart's standing orders.
    "telegram": (20.0, 62.0),
    "string_tag": (295.0, 344.0),
    "port_pin": (500.0, 300.0),
    # The sortie frame (CareerSortiePage: Sheet at 30, 50, its roll at 570, -6.7 on it, its title card) and the
    # document column (Document at 637, 58), which the clipboard, its sheets and clip and the orders slip stand in.
    "sortie_sheet": (14.0, 34.0),
    "sortie_title": (47.3, 397.3),
    "sortie_roll": (589.0, 32.3),
    "pin_objective": (290.0, 240.0),
    "pin_threat": (330.0, 240.0),
    "stamp_met": (290.0, 280.0),
    "stamp_missed": (350.0, 280.0),
    "orders_slip": (634.0, 55.0),
    "clipboard": (617.0, 38.0),
    "clipboard_clip": (778.3, 43.7),
    "sheet_blank": (643.0, 79.0),
    "sheet_chit": (643.0, 79.0),
    # The refit's blueprint lies where the sortie frame does.
    "blueprint": (14.0, 34.0),
    "slot_pin": (420.0, 180.0),
    "swatch_frame": (700.0, 300.0),
    # Centred on the right page, above its body.
    "zeppelin_cutaway": (551.0, 139.0),
    "zeppelin_highlight": (551.0, 139.0),
    # The roster's wall, behind the shelf.
    "wall": (0.0, 0.0),
    # The strips' frames: the open log with room for the cover standing up, the two pages likewise for a leaf,
    # and the clipboard's top sheet turning up over its clip, cut at the rail's foot.
    "log_open": (80.0, 24.0),
    "leaf_turn": (128.0, 56.0),
    "sheet_flip": (610.0, 49.0),
}

# The zeppelin cutaway (the prototype's airship(), 640x204, laid in the slot's "ship" rectangle): the hull, and
# each module's compartments as (module, x, y, width, height) clipped to the hull. Module n is highlight frame n.
HULL = (320.0, 95.0, 300.0, 78.0)
COMPARTMENTS = [(4, 20, 17, 150, 78), (4, 170, 17, 150, 78), (4, 320, 17, 150, 78), (4, 470, 17, 150, 78),
                (5, 20, 95, 110, 78), (3, 130, 95, 100, 45), (8, 130, 140, 100, 33), (0, 230, 95, 170, 78),
                (1, 400, 95, 70, 78), (7, 470, 95, 90, 45), (2, 470, 140, 90, 33), (6, 560, 95, 60, 78)]
MODULE_COLOURS = [(0.69, 0.28, 0.23), (0.79, 0.54, 0.17), (0.52, 0.41, 0.68), (0.60, 0.29, 0.29), (0.56, 0.68, 0.42),
                  (0.30, 0.44, 0.66), (0.80, 0.73, 0.27), (0.37, 0.61, 0.56), (0.78, 0.42, 0.60)]
BLUEPRINT = (0.141, 0.314, 0.478)

# The open log on the screen: its spine's x, its middle line and the half height of its pages, and how
# far a page's head and tail edges dip into the gutter.
SPINE_X = 533.5
BOOK_YC = 326.0
BOOK_HALF = 231.0
BOOK_DIP = 4.0

# The height a turning half or leaf hinges at: over the pages (8 px), so a half turned shut lies on the other.
HINGE_Z = 8.5

# Slots that fill their frame: no shadow catcher under them.
NO_CATCHER = {"table", "page_left", "page_right", "watch_face", "watch_hand", "port_pin", "stamp_met", "stamp_missed",
              "swatch_frame", "zeppelin_highlight", "wall"}


# Slots that fill their frame edge to edge, rendered without alpha.
OPAQUE = {"table", "wall"}


def srgb(r, g, b):
    """A linear colour from an sRGB triple in 0..1."""
    def lin(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (lin(r), lin(g), lin(b), 1.0)


def W(x, y, z=0.0):
    """Authored screen pixels (y down) and a height in pixels to world units."""
    return Vector((x * S, -y * S, z * S))


# ---------------------------------------------------------------- geometry

def rounded_rect(x, y, w, h, radii, seg=8):
    """Outline points of a rectangle with per-corner radii (tl, tr, br, bl), screen pixels."""
    tl, tr, br, bl = radii
    pts = []

    def arc(cx, cy, r, a0, a1):
        if r <= 0:
            pts.append((cx, cy))
            return
        for i in range(seg + 1):
            a = math.radians(a0 + (a1 - a0) * i / seg)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))

    # Screen y runs down, so angles run clockwise on screen.
    arc(x + tl, y + tl, tl, 180, 270)
    arc(x + w - tr, y + tr, tr, 270, 360)
    arc(x + w - br, y + h - br, br, 0, 90)
    arc(x + bl, y + h - bl, bl, 90, 180)
    return pts


def circle(cx, cy, r, seg=64):
    return [(cx + r * math.cos(2 * math.pi * i / seg), cy + r * math.sin(2 * math.pi * i / seg)) for i in range(seg)]


def slab(name, coll, pts, z0, z1, mat, bevel=0.0, seg=3, origin=(0.0, 0.0), smooth=True):
    """A prism of the outline pts (screen pixels, relative to origin) from height z0 to z1 pixels."""
    ox, oy = origin
    name = f"{coll.name}.{name}"
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    verts =[bm.verts.new(W(ox + px, oy + py, z1)) for px, py in pts]
    face = bm.faces.new(verts)
    ext = bmesh.ops.extrude_face_region(bm, geom=[face])
    down = [v for v in ext["geom"] if isinstance(v, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=down, vec=Vector((0, 0, (z0 - z1) * S)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    me.materials.append(mat)
    if bevel > 0:
        mod = ob.modifiers.new("bevel", "BEVEL")
        mod.width = bevel * S
        mod.segments = seg
        mod.limit_method = "ANGLE"
        mod.harden_normals = True
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    return ob


def sheet(name, coll, pts, z, mat, origin=(0.0, 0.0)):
    """A single flat face of the outline pts at height z pixels, smooth shaded once it is bent."""
    ox, oy = origin
    name = f"{coll.name}.{name}"
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    face = bm.faces.new([bm.verts.new(W(ox + px, oy + py, z)) for px, py in pts])
    bm.normal_update()
    if face.normal.z < 0:
        face.normal_flip()
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    me.materials.append(mat)
    return ob


def book_bend(ob, band, depth, rounded, dip=BOOK_DIP, curl_x=None, curl=0.0):
    """Bends ob into the open log's gutter. Within `band` px of the spine the surface drops `depth`
    px, a pinch for a page and a rounded trough for the boards, and draws in toward the book's middle
    line, so the head and tail edges dip `dip` px as a lower surface would seen from the lamp. The
    flat rest of the page, where the text stands, does not move. At curl_x the fore-edge rolls down
    `curl` px over its last 6 px."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    xs = [SPINE_X + band * k / 24.0 for k in range(-24, 25)]
    if curl_x is not None:
        xs += [curl_x + k * 0.75 for k in range(-8, 9)]
    for x in xs:
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(x * S, 0, 0), plane_no=(1, 0, 0))
    for v in bm.verts:
        sx, sy = v.co.x / S, -v.co.y / S
        t = max(0.0, 1.0 - abs(sx - SPINE_X) / band)
        p = t * t * (3 - 2 * t) if rounded else t * t
        z = -depth * p
        if curl_x is not None:
            u = max(0.0, 1.0 - abs(sx - curl_x) / 6.0)
            z -= curl * u * u
        v.co.z += z * S
        v.co.y = -(BOOK_YC + (sy - BOOK_YC) * (1.0 - dip / BOOK_HALF * p)) * S
    bm.to_mesh(ob.data)
    bm.free()


def corner_piece(cx, cy, sx, sy, r, leg):
    """A corner protector's outline: the corner at (cx, cy) rounded by r, its legs running sx and sy."""
    pts = [(cx, cy + sy * leg)]
    for i in range(9):
        a = math.radians(90 * i / 8)
        pts.append((cx + sx * (r - r * math.cos(a)), cy + sy * (r - r * math.sin(a))))
    pts.append((cx + sx * leg, cy))
    return pts


def ring(name, coll, cx, cy, r0, r1, a0, a1, z, mat, origin, seg=48):
    """A flat annulus sector at height z (degrees clockwise from twelve o'clock on screen)."""
    ox, oy = origin
    name = f"{coll.name}.{name}"
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    outer, inner = [], []
    for i in range(seg + 1):
        a = math.radians(a0 + (a1 - a0) * i / seg)
        outer.append(bm.verts.new(W(ox + cx + r1 * math.sin(a), oy + cy - r1 * math.cos(a), z)))
        inner.append(bm.verts.new(W(ox + cx + r0 * math.sin(a), oy + cy - r0 * math.cos(a), z)))
    for i in range(seg):
        bm.faces.new((outer[i], outer[i + 1], inner[i + 1], inner[i]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6)
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0:
            f.normal_flip()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    me.materials.append(mat)
    return ob


def cylinder(name, coll, at, radius, depth, rot, mat, verts=32, bevel=0.0):
    """A cylinder centred at screen pixels `at` = (x, y, z), radius and depth in pixels."""
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius * S, depth=depth * S,
                                        location=W(*at), rotation=rot)
    ob = bpy.context.active_object
    ob.name = ob.data.name = f"{coll.name}.{name}"
    for c in ob.users_collection:
        c.objects.unlink(ob)
    coll.objects.link(ob)
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.use_smooth = True
    if bevel > 0:
        mod = ob.modifiers.new("bevel", "BEVEL")
        mod.width = bevel * S
        mod.segments = 3
        mod.harden_normals = True
    return ob


def text(name, coll, body, at, size, mat, bold=0.0):
    name = f"{coll.name}.{name}"
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body
    cu.size = size * S
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    cu.offset = bold * S
    ob = bpy.data.objects.new(name, cu)
    ob.location = W(*at)
    coll.objects.link(ob)
    cu.materials.append(mat)
    return ob


# ---------------------------------------------------------------- materials

def node_mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    return m, nt, bsdf


def coords(nt):
    tc = nt.nodes.new("ShaderNodeTexCoord")
    return tc.outputs["Object"]


def noise(nt, vec, scale, detail=6.0, rough=0.6):
    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail
    n.inputs["Roughness"].default_value = rough
    nt.links.new(vec, n.inputs["Vector"])
    return n.outputs["Fac"]


def ramp(nt, fac, stops):
    r = nt.nodes.new("ShaderNodeValToRGB")
    els = r.color_ramp.elements
    els[0].position, els[0].color = stops[0]
    els[1].position, els[1].color = stops[-1]
    for pos, col in stops[1:-1]:
        e = els.new(pos)
        e.color = col
    nt.links.new(fac, r.inputs["Fac"])
    return r.outputs["Color"]


def math_node(nt, op, a, b=None, clamp=False):
    m = nt.nodes.new("ShaderNodeMath")
    m.operation = op
    m.use_clamp = clamp
    for i, v in enumerate((a, b)):
        if v is None:
            continue
        if isinstance(v, (int, float)):
            m.inputs[i].default_value = v
        else:
            nt.links.new(v, m.inputs[i])
    return m.outputs[0]


def mix_col(nt, fac, a, b, blend="MIX"):
    m = nt.nodes.new("ShaderNodeMix")
    m.data_type = "RGBA"
    m.blend_type = blend
    for sock, v in ((m.inputs[0], fac), (m.inputs[6], a), (m.inputs[7], b)):
        if isinstance(v, (int, float)):
            sock.default_value = v
        elif isinstance(v, tuple):
            sock.default_value = v
        else:
            nt.links.new(v, sock)
    return m.outputs[2]


def times(nt, col, factor):
    """A colour times a float socket."""
    g = nt.nodes.new("ShaderNodeCombineXYZ")
    for i in range(3):
        nt.links.new(factor, g.inputs[i])
    return mix_col(nt, 1.0, col, g.outputs[0], "MULTIPLY")


def bump(nt, height, strength, distance=0.002):
    b = nt.nodes.new("ShaderNodeBump")
    b.inputs["Strength"].default_value = strength
    b.inputs["Distance"].default_value = distance
    nt.links.new(height, b.inputs["Height"])
    return b.outputs["Normal"]


def spine_shade(nt, vec, spine_x, reach, depth):
    """A 0..1 factor, `depth` darker toward the vertical line x = spine_x (world units)."""
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(vec, sep.inputs[0])
    d = math_node(nt, "ABSOLUTE", math_node(nt, "SUBTRACT", sep.outputs["X"], spine_x))
    t = math_node(nt, "DIVIDE", d, reach, clamp=True)
    t = math_node(nt, "POWER", t, 0.6)
    return math_node(nt, "ADD", math_node(nt, "MULTIPLY", t, depth), 1.0 - depth)


def leather(name, base=(0.29, 0.135, 0.065), spine_x=None, round_x=None):
    """Worn leather; spine_x darkens it toward a book's gutter, round_x = (middle x, half width) toward both edges
    of a rounded spine, as the lamp falls off round it."""
    m, nt, bsdf = node_mat(name)
    v = coords(nt)
    grain = nt.nodes.new("ShaderNodeTexVoronoi")
    grain.inputs["Scale"].default_value = 40.0
    nt.links.new(v, grain.inputs["Vector"])
    mottle = noise(nt, v, 4.0, 8.0, 0.65)
    wear = noise(nt, v, 1.6, 4.0, 0.5)
    dark = srgb(base[0] * 0.45, base[1] * 0.42, base[2] * 0.4)
    mid = srgb(*base)
    light = srgb(min(1, base[0] * 1.45), min(1, base[1] * 1.4), min(1, base[2] * 1.3))
    col = ramp(nt, mottle, [(0.3, dark), (0.5, mid), (0.72, light)])
    worn = math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", wear, 0.55, clamp=True), 1.6, clamp=True)
    col = mix_col(nt, worn, col, srgb(base[0] * 1.6, base[1] * 1.45, base[2] * 1.2))
    if spine_x is not None:
        col = times(nt, col, spine_shade(nt, v, spine_x, 0.22, 0.55))
    if round_x is not None:
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        nt.links.new(v, sep.inputs[0])
        # Offset toward the lamp's side, so the left of the spine stays the lighter.
        t = math_node(nt, "DIVIDE", math_node(nt, "ABSOLUTE", math_node(nt, "SUBTRACT", sep.outputs["X"], round_x[0] - 0.1 * round_x[1])),
                      round_x[1] * 1.1, clamp=True)
        col = times(nt, col, math_node(nt, "SUBTRACT", 1.0, math_node(nt, "MULTIPLY", math_node(nt, "POWER", t, 2.2), 0.62)))
    nt.links.new(col, bsdf.inputs["Base Color"])
    rough = math_node(nt, "ADD", math_node(nt, "MULTIPLY", grain.outputs["Distance"], 0.25), 0.45)
    nt.links.new(rough, bsdf.inputs["Roughness"])
    nt.links.new(bump(nt, grain.outputs["Distance"], 0.35), bsdf.inputs["Normal"])
    return m


def paper(name, base=(0.86, 0.84, 0.75), spine_x=None, fibre=0.06, gutter=(0.30, 0.5), fore_x=None, worn=None, uv=False):
    """Paper; `uv` reads its grain from the mesh's UVs, a bending sheet's resting place (grid_sheet), so it rides along."""
    m, nt, bsdf = node_mat(name)
    v = nt.nodes.new("ShaderNodeTexCoord").outputs["UV"] if uv else coords(nt)
    fib = noise(nt, v, 90.0, 4.0, 0.7)
    stain = noise(nt, v, 2.5, 6.0, 0.6)
    tone = math_node(nt, "ADD", math_node(nt, "MULTIPLY", fib, fibre), 1.0 - fibre / 2)
    col = mix_col(nt, math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", stain, 0.45, clamp=True), 1.2, clamp=True),
                  srgb(*base), srgb(base[0] * 0.93, base[1] * 0.86, base[2] * 0.70))
    if worn is not None:
        # Edges handled darker: within a few uneven pixels of the sheet's rectangle (x0, top, x1, bottom).
        x0, y0, x1, y1 = worn
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        nt.links.new(v, sep.inputs[0])
        d = math_node(nt, "MINIMUM", math_node(nt, "MINIMUM", math_node(nt, "SUBTRACT", sep.outputs["X"], x0),
                                                 math_node(nt, "SUBTRACT", x1, sep.outputs["X"])),
                      math_node(nt, "MINIMUM", math_node(nt, "SUBTRACT", y0, sep.outputs["Y"]),
                                math_node(nt, "SUBTRACT", sep.outputs["Y"], y1)))
        d = math_node(nt, "ADD", d, math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", noise(nt, v, 25.0, 4.0, 0.6), 0.5), 0.06))
        wear = math_node(nt, "SUBTRACT", 1.0, math_node(nt, "DIVIDE", d, 0.06, clamp=True))
        col = mix_col(nt, math_node(nt, "MULTIPLY", math_node(nt, "POWER", wear, 1.5), 0.55), col,
                      srgb(base[0] * 0.78, base[1] * 0.68, base[2] * 0.48))
    shade = tone
    if spine_x is not None:
        # The gutter's shadow, inside the page's 24 px margin at the spine but for a faint tail.
        shade = math_node(nt, "MULTIPLY", shade, spine_shade(nt, v, spine_x, *gutter))
        # The deepest fold, where the lamp cannot reach.
        shade = math_node(nt, "MULTIPLY", shade, spine_shade(nt, v, spine_x, 0.06, 0.5))
    if fore_x is not None:
        shade = math_node(nt, "MULTIPLY", shade, spine_shade(nt, v, fore_x, 0.07, 0.18))
    col = times(nt, col, shade)
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85
    nt.links.new(bump(nt, fib, 0.05), bsdf.inputs["Normal"])
    return m


def brass(name, base=(0.80, 0.60, 0.32), rough=0.28, tarnish=0.35):
    m, nt, bsdf = node_mat(name)
    v = coords(nt)
    n1 = noise(nt, v, 30.0, 6.0, 0.6)
    n2 = noise(nt, v, 3.0, 4.0, 0.5)
    tf = math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", n2, 0.5, clamp=True), tarnish * 4, clamp=True)
    col = mix_col(nt, tf, srgb(*base), srgb(base[0] * 0.55, base[1] * 0.45, base[2] * 0.30))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 1.0
    r = math_node(nt, "ADD", math_node(nt, "MULTIPLY", n1, 0.18), rough)
    nt.links.new(math_node(nt, "ADD", r, math_node(nt, "MULTIPLY", tf, 0.2)), bsdf.inputs["Roughness"])
    nt.links.new(bump(nt, n1, 0.08), bsdf.inputs["Normal"])
    return m


def plain(name, rgb, rough=0.5, metal=0.0):
    m, nt, bsdf = node_mat(name)
    bsdf.inputs["Base Color"].default_value = srgb(*rgb)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    return m


def wood(name, shade=1.0, upright=False):
    """The table's wood; `shade` darkens it and `upright` runs its grain down the screen."""
    m, nt, bsdf = node_mat(name)
    tc = nt.nodes.new("ShaderNodeTexCoord")
    info = nt.nodes.new("ShaderNodeObjectInfo")
    shift = nt.nodes.new("ShaderNodeVectorMath")
    shift.operation = "ADD"
    grain = tc.outputs["Object"]
    if upright:
        turn = nt.nodes.new("ShaderNodeMapping")
        turn.inputs["Rotation"].default_value = (0.0, 0.0, math.pi / 2)
        nt.links.new(grain, turn.inputs["Vector"])
        grain = turn.outputs[0]
    nt.links.new(grain, shift.inputs[0])
    scaled = nt.nodes.new("ShaderNodeVectorMath")
    scaled.operation = "SCALE"
    nt.links.new(info.outputs["Random"], scaled.inputs[0])
    scaled.inputs["Scale"].default_value = 37.0
    nt.links.new(scaled.outputs[0], shift.inputs[1])
    # Long grain along X: squash the coordinates across the board.
    squash = nt.nodes.new("ShaderNodeMapping")
    squash.inputs["Scale"].default_value = (0.12, 1.4, 1.0)
    nt.links.new(shift.outputs[0], squash.inputs["Vector"])
    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "Y"
    wave.inputs["Scale"].default_value = 1.8
    wave.inputs["Distortion"].default_value = 9.0
    wave.inputs["Detail"].default_value = 5.0
    wave.inputs["Detail Scale"].default_value = 1.2
    nt.links.new(squash.outputs[0], wave.inputs["Vector"])
    # Streaks of varying width along the grain, and fine pores in long dark lines.
    streak = nt.nodes.new("ShaderNodeMapping")
    streak.inputs["Scale"].default_value = (0.08, 7.0, 1.0)
    nt.links.new(shift.outputs[0], streak.inputs["Vector"])
    figure = noise(nt, streak.outputs[0], 2.0, 12.0, 0.72)
    pores = nt.nodes.new("ShaderNodeMapping")
    pores.inputs["Scale"].default_value = (0.6, 30.0, 1.0)
    nt.links.new(shift.outputs[0], pores.inputs["Vector"])
    fine = noise(nt, pores.outputs[0], 3.0, 4.0, 0.6)
    fac = math_node(nt, "ADD", math_node(nt, "MULTIPLY", figure, 0.65), math_node(nt, "MULTIPLY", wave.outputs["Fac"], 0.35))
    col = ramp(nt, fac, [(0.25, srgb(0.11, 0.055, 0.025)), (0.45, srgb(0.21, 0.105, 0.05)),
                         (0.6, srgb(0.30, 0.155, 0.075)), (0.75, srgb(0.36, 0.20, 0.10))])
    col = mix_col(nt, math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", fine, 0.48, clamp=True), 4.0, clamp=True),
                  col, srgb(0.07, 0.035, 0.015))
    # Each plank a shade of its own.
    col = times(nt, col, math_node(nt, "ADD", math_node(nt, "MULTIPLY", info.outputs["Random"], 0.3), 0.82))
    # The lamp's pool: the table darkens toward its edges, out of the light.
    away = nt.nodes.new("ShaderNodeVectorMath")
    away.operation = "DISTANCE"
    nt.links.new(tc.outputs["Object"], away.inputs[0])
    away.inputs[1].default_value = W(500, 260)
    t = math_node(nt, "DIVIDE", away.outputs["Value"], 6.5, clamp=True)
    col = times(nt, col, math_node(nt, "SUBTRACT", 1.0, math_node(nt, "MULTIPLY", math_node(nt, "POWER", t, 1.6), 0.7)))
    if shade != 1.0:
        col = times(nt, col, math_node(nt, "ADD", shade, 0.0))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.38
    if "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = 0.25
    nt.links.new(bump(nt, wave.outputs["Fac"], 0.12), bsdf.inputs["Normal"])
    return m


def silk(name, base=(0.68, 0.07, 0.08)):
    """Red silk with a sheen, its fine ribs running across the ribbon."""
    m, nt, bsdf = node_mat(name)
    v = coords(nt)
    ribs = nt.nodes.new("ShaderNodeMapping")
    ribs.inputs["Scale"].default_value = (1.0, 40.0, 1.0)
    nt.links.new(v, ribs.inputs["Vector"])
    weave = noise(nt, ribs.outputs[0], 2.0, 2.0, 0.5)
    col = ramp(nt, weave, [(0.35, srgb(base[0] * 0.72, base[1] * 0.7, base[2] * 0.7)), (0.65, srgb(*base))])
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.3
    for key, value in (("Sheen Weight", 0.8), ("Anisotropic", 0.5)):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = value
    if "Sheen Tint" in bsdf.inputs:
        bsdf.inputs["Sheen Tint"].default_value = srgb(1.0, 0.72, 0.70)
    nt.links.new(bump(nt, weave, 0.08), bsdf.inputs["Normal"])
    return m


# ---------------------------------------------------------------- the objects

def new_coll(name):
    c = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(c)
    return c


def build_table(c, o, w, h):
    mat = wood("wood")
    planks, gap = 6, 1.6
    pitch = (h + 8) / planks
    for i in range(planks):
        y0 = -4 + i * pitch + gap / 2
        y1 = -4 + (i + 1) * pitch - gap / 2
        slab(f"plank{i}", c, rounded_rect(-4, y0, w + 8, y1 - y0, (1, 1, 1, 1), 2), -20, 0, mat, bevel=1.2, origin=o)
    # The grooves between planks.
    slab("under", c, rounded_rect(-4, -4, w + 8, h + 8, (0, 0, 0, 0), 1), -22, -1.5, plain("groove", (0.04, 0.02, 0.01), 0.9), origin=o)
    build_props(c)


def build_wall(c, o, w, h):
    """The roster's wall: dark oak panelling, upright boards darker than the shelf that hangs on it, and a dado
    rail across the strip the shelf leaves bare below it (the shelf ends at y 502)."""
    boards = wood("wall_boards", shade=0.48, upright=True)
    rail = wood("wall_dado", shade=0.8)
    n = 14
    pitch = (w + 8) / n
    for i in range(n):
        slab(f"board{i}", c, rounded_rect(-4 + i * pitch + 0.9, -4, pitch - 1.8, h + 8, (1, 1, 1, 1), 2), 0, 8, boards,
             bevel=1.4, origin=o)
    slab("grooves", c, rounded_rect(-4, -4, w + 8, h + 8, (0, 0, 0, 0), 1), 0, 6.5, plain("wall_groove", (0.03, 0.015, 0.008), 0.9), origin=o)
    slab("dado", c, rounded_rect(-4, 546, w + 8, 18, (0, 0, 0, 0), 1), 8, 18, rail, bevel=4.0, seg=5, origin=o)
    slab("dado_bead", c, rounded_rect(-4, 564, w + 8, 4, (0, 0, 0, 0), 1), 8, 12, rail, bevel=1.6, seg=4, origin=o)


def build_board(c, o, right):
    lea = leather("leather_board_" + ("r" if right else "l"),
                  spine_x=(o[0] + (42 if right else 451)) * S)
    pap = paper("stack_" + ("r" if right else "l"), base=(0.86, 0.80, 0.64))
    br = brass("brass_corner_" + ("r" if right else "l"), rough=0.35, tarnish=0.5)
    pap2 = paper("stack_shade_" + ("r" if right else "l"), base=(0.78, 0.72, 0.58))
    band = plain("headband_" + ("r" if right else "l"), (0.45, 0.10, 0.08), 0.6)
    r = 9
    radii = (0, r, r, 0) if right else (r, 0, 0, r)
    # The board rolls down into a rounded spine where it meets the other half. Every bend stays above
    # the table: the shadow catcher hides whatever sinks below it.
    board = slab("board", c, rounded_rect(42, 42, 409, 494, radii), 0, 5, lea, bevel=1.4, origin=o)
    book_bend(board, 40, 4.5, True)
    # The page block under the drawn page: its leaves step out past the page at the fore-edge, head and
    # tail as a few page edges, and pinch into the gutter with the pages.
    # Every leaf stands above the leather's top (5 px), or the board would hide it until the spine.
    for i in range(5):
        e = (i + 1) * 1.6
        x0, x1 = (42, 434 + e) if right else (59 - e, 451)
        top = 8.0 - i * 0.55
        leaf = slab(f"leaves{i}", c, rounded_rect(x0, 58 - e, x1 - x0, 462 + 2 * e, (0.8, 0.8, 0.8, 0.8), 1),
                    top - 0.55, top, pap if i % 2 == 0 else pap2, bevel=0.25, seg=2, origin=o)
        book_bend(leaf, 22, top - 0.6, False)
    # The headband at the spine's head and tail, half on each board.
    hx = 42 if right else 444
    for hy in (47.5, 525.5):
        hb = slab("headband", c, rounded_rect(hx, hy, 7, 5, (1.5, 1.5, 1.5, 1.5), 3), 1.5, 6.0, band, bevel=1.8, seg=4, origin=o)
        book_bend(hb, 22, 1.2, False)
    # Brass corner protectors on the outer corners.
    for top in (True, False):
        cy, sy = (42, 1) if top else (536, -1)
        cx, sxn = (451, -1) if right else (42, 1)
        slab("corner", c, corner_piece(cx, cy, sxn, sy, r, 30), 4.5, 8, br, bevel=0.8, origin=o)


def build_page(c, o, right):
    # The page fills its frame (the text stands 24 px in from every side); only the gutter band and
    # the fore-edge bend. The right page's gutter faces the lamp, so it takes a deeper painted shadow.
    fore = o[0] + (392 if right else 0)
    mat = paper("page_" + ("r" if right else "l"), spine_x=SPINE_X * S, gutter=(0.30, 0.62 if right else 0.48),
                fore_x=fore * S)
    page = sheet("page", c, rounded_rect(-3, 0, 398, 462, (0, 0, 0, 0), 1), 8, mat, origin=o)
    book_bend(page, 22, 12, False, curl_x=fore, curl=2.0)


def build_cover(c, o):
    lea = leather("leather_cover")
    spine = leather("leather_spine", base=(0.26, 0.12, 0.055))
    pap = paper("cover_block", base=(0.88, 0.82, 0.66))
    br = brass("brass_plate", base=(0.86, 0.68, 0.38), rough=0.22, tarnish=0.25)
    gilt = brass("gilt", base=(0.75, 0.58, 0.30), rough=0.4, tarnish=0.2)
    slab("block", c, rounded_rect(28, 28, 121, 159, (1, 4, 4, 1)), 0.5, 5, pap, bevel=0.6, origin=o)
    slab("leather", c, rounded_rect(24, 24, 122, 160, (2, 7, 7, 2)), 2, 7, lea, bevel=1.2, origin=o)
    slab("spine", c, rounded_rect(24, 24, 12, 160, (2, 1, 1, 2)), 2, 9, spine, bevel=3, seg=5, origin=o)
    for x0, y0, w, h in ((44, 32, 94, 1.2), (44, 175.8, 94, 1.2), (44, 32, 1.2, 145), (136.8, 32, 1.2, 145)):
        slab("tooling", c, rounded_rect(x0, y0, w, h, (0, 0, 0, 0), 1), 6.6, 7.2, gilt, origin=o, smooth=False)
    slab("plate_rim", c, rounded_rect(36.5, 84.5, 100, 42, (2.5, 2.5, 2.5, 2.5)), 6.5, 7.6, gilt, bevel=0.6, origin=o)
    slab("plate", c, rounded_rect(38.5, 86.5, 96, 38, (2, 2, 2, 2)), 7, 9.2, br, bevel=2.0, seg=5, origin=o)
    for top in (True, False):
        cy, sy = (24, 1) if top else (184, -1)
        slab("corner", c, corner_piece(146, cy, -1, sy, 7, 20), 6.5, 8.2, gilt, bevel=0.6, origin=o)


def build_tabs(c, o):
    off = leather("leather_tab", base=(0.16, 0.10, 0.06))
    on = brass("brass_tab", base=(0.88, 0.70, 0.40), rough=0.24, tarnish=0.2)
    for i, mat in enumerate((off, on)):
        slab(f"tab{i}", c, rounded_rect(i * 71 + 0.6, 0.6, 69.8, 37.4, (6, 6, 1.5, 1.5)), 0, 4, mat, bevel=2.6, seg=5, origin=o)


def build_plaque(c, o):
    rim = brass("brass_rim", base=(0.55, 0.38, 0.18), rough=0.35, tarnish=0.5)
    face = brass("brass_face", base=(0.90, 0.74, 0.46), rough=0.22, tarnish=0.15)
    slab("rim", c, rounded_rect(4, 4, 122, 28, (14, 14, 14, 14), 10), 0, 3, rim, bevel=1.0, origin=o)
    slab("face", c, rounded_rect(6.5, 6.5, 117, 23, (11.5, 11.5, 11.5, 11.5), 10), 0, 4.2, face, bevel=3.0, seg=6, origin=o)


def build_note(c, o):
    """A sheet of note paper with a fold across it, a crease at one corner, a slight cockle and
    edges worn darker; the creases are shallow, so lines written over them stay plain."""
    # A fold across the middle, and a crease across the foot's right corner (lit on one side by the
    # lamp, shaded on the other), away from the heading at the top left.
    return paper_sheet(c, o, "note_paper", (8, 8, 190, 150), (0.90, 0.88, 0.80), 0.12, (48, 38),
                       [((8, 76), (198, 70), -2.0, 3.5), ((146, 158), (198, 114), 1.5, 3.0)])


def paper_sheet(c, o, mat_name, rect, base, fibre, cuts, folds, cockle=0.35, z0=3.0, radius=1.5, worn=True):
    """A sheet of paper over rect (frame pixels) with folds ((a, b, depth, width), a crease along a-b), a cockle
    of `cockle` px and edges worn darker. It is cut `cuts` (across, down) times so the folds bend smoothly."""
    ox, oy = o
    x0, y0, w, h = rect
    wear = ((ox + x0) * S, -(oy + y0) * S, (ox + x0 + w) * S, -(oy + y0 + h) * S) if worn else None
    mat = paper(mat_name, base=base, fibre=fibre, worn=wear)
    ob = sheet("sheet", c, rounded_rect(x0, y0, w, h, (radius,) * 4, 2), z0, mat, origin=o)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for k in range(1, cuts[0]):
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=W(ox + x0 + k * w / cuts[0], 0), plane_no=(1, 0, 0))
    for k in range(1, cuts[1]):
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=W(0, oy + y0 + k * h / cuts[1]), plane_no=(0, 1, 0))
    for v in bm.verts:
        x, y = v.co.x / S - ox, -v.co.y / S - oy
        z = cockle * mnoise.noise(Vector((x / 45.0, y / 45.0, 0.5)))
        for (ax, ay), (bx, by), depth, width in folds:
            dx, dy = bx - ax, by - ay
            d = abs((x - ax) * dy - (y - ay) * dx) / math.hypot(dx, dy)
            if d < width:
                z += depth * (1 - d / width)
        v.co.z += z * S
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def along(name, coll, p0, p1, s0, s1, r0, r1, z, mat, verts=6):
    """A cone or cylinder from fraction s0 to s1 of the line p0-p1 (screen pixels), radius r0 to r1,
    its axis z pixels above the table."""
    a, b = W(*p0, z), W(*p1, z)
    d = b - a
    start, end = a + d * s0, a + d * s1
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r0 * S, radius2=r1 * S, depth=(end - start).length,
                                    location=(start + end) / 2)
    ob = bpy.context.active_object
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d)
    ob.name = ob.data.name = f"{coll.name}.{name}"
    for col in ob.users_collection:
        col.objects.unlink(ob)
    coll.objects.link(ob)
    ob.data.materials.append(mat)
    return ob


def build_props(c):
    """The table's props, in the strip the roster's shelf leaves bare below it (the shelf ends at y 502): a pencil,
    a brass pocket compass and a coffee ring. The compass stays above y 590, where the Chart's paper ends."""
    # A green lacquered pencil, brass ferrule and red eraser, sharpened to a graphite point.
    p0, p1 = (52, 586), (204, 548)
    lacquer = plain("pencil_lacquer", (0.10, 0.24, 0.14), 0.35)
    for name, s0, s1, r0, r1, mat in (
            ("eraser", 0.0, 0.06, 3.3, 3.3, plain("pencil_eraser", (0.62, 0.22, 0.18), 0.8)),
            ("ferrule", 0.06, 0.14, 3.7, 3.7, brass("pencil_ferrule", rough=0.3, tarnish=0.3)),
            ("body", 0.14, 0.86, 3.6, 3.6, lacquer),
            ("cone", 0.86, 0.97, 3.6, 0.9, plain("pencil_wood", (0.78, 0.60, 0.40), 0.7)),
            ("lead", 0.97, 1.0, 0.9, 0.05, plain("pencil_lead", (0.12, 0.12, 0.13), 0.4, 0.3))):
        along(name, c, p0, p1, s0, s1, r0, r1, 3.6, mat, verts=6 if name in ("body", "cone") else 16)

    # A brass pocket compass, its card turned off north as it lies.
    case = brass("compass_case", base=(0.80, 0.62, 0.34), rough=0.25, tarnish=0.4)
    card = plain("compass_card", (0.90, 0.86, 0.74), 0.4)
    ink = plain("compass_ink", (0.10, 0.08, 0.06), 0.6)
    red = plain("compass_north", (0.62, 0.12, 0.08), 0.4)
    cx, cy, turn = 990.0, 549.0, math.radians(18)
    slab("compass_case", c, circle(cx, cy, 40), 0, 9, case, bevel=4, seg=6)
    slab("compass_bezel", c, circle(cx, cy, 36.5), 8, 10.5, case, bevel=1.4, seg=4)
    slab("compass_card", c, circle(cx, cy, 32.5, 96), 8, 10.6, card)
    ring("compass_ring", c, cx, cy, 25.5, 26.3, 0, 360, 10.7, ink, (0, 0), seg=96)

    def rot(dx, dy):
        return (cx + dx * math.cos(turn) - dy * math.sin(turn), cy + dx * math.sin(turn) + dy * math.cos(turn))
    for i in range(32):
        a = math.radians(i * 11.25)
        inner = 26.3 if i % 4 == 0 else 28.5
        pts = [rot(r * math.sin(a) + s * 0.3 * math.cos(a), -r * math.cos(a) + s * 0.3 * math.sin(a))
               for r, s in ((inner, -1), (31.5, -1), (31.5, 1), (inner, 1))]
        slab(f"compass_tick{i}", c, pts, 10.6, 10.8, ink, smooth=False)
    for i, label in enumerate("NESW"):
        a = math.radians(i * 90)
        lx, ly = rot(20.5 * math.sin(a), -20.5 * math.cos(a))
        t = text("compass_" + label, c, label, (lx, ly, 10.8), 7.0, red if label == "N" else ink, bold=0.2)
        t.rotation_euler = (0, 0, -turn - a)
    # The needle: a long diamond, its north half red, on a brass pivot.
    for half, mat in ((-1, red), (1, ink)):
        pts = [rot(0, half * 17), rot(2.4, 0), rot(-2.4, 0)]
        slab(f"compass_needle{half}", c, pts, 11, 11.8, mat, smooth=False)
    slab("compass_pivot", c, circle(cx, cy, 2.0, 24), 11, 12.6, case, bevel=0.8)

    # A coffee ring left by a cup: a darker rim and a faint stain inside, unevenly dried.
    rx, ry = 318.0, 556.0
    stain = bpy.data.materials.new("coffee_ring")
    stain.use_nodes = True
    nt = stain.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = srgb(0.12, 0.06, 0.025)
    bsdf.inputs["Roughness"].default_value = 0.5
    v = coords(nt)
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(v, sep.inputs[0])
    dist = math_node(nt, "SQRT", math_node(nt, "ADD", math_node(nt, "POWER", math_node(nt, "SUBTRACT", sep.outputs["X"], rx * S), 2),
                                           math_node(nt, "POWER", math_node(nt, "ADD", sep.outputs["Y"], ry * S), 2)))
    wobble = math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", noise(nt, v, 12.0, 3.0, 0.5), 0.5), 0.03)
    rim = math_node(nt, "SUBTRACT", 1.0, math_node(nt, "DIVIDE", math_node(nt, "ABSOLUTE", math_node(
        nt, "SUBTRACT", math_node(nt, "ADD", dist, wobble), 0.31)), 0.022, clamp=True))
    patchy = noise(nt, v, 9.0, 4.0, 0.6)
    alpha = math_node(nt, "MULTIPLY", math_node(nt, "ADD", math_node(nt, "MULTIPLY", rim, 0.5), 0.06),
                      math_node(nt, "ADD", patchy, 0.35))
    inside = math_node(nt, "LESS_THAN", dist, 0.335)
    nt.links.new(math_node(nt, "MULTIPLY", alpha, inside), bsdf.inputs["Alpha"])
    sheet("coffee_ring", c, circle(rx, ry, 36, 96), 0.05, stain)


def build_watch_case(c, o):
    case = brass("brass_case", base=(0.82, 0.64, 0.36), rough=0.22, tarnish=0.25)
    dark = plain("case_inside", (0.10, 0.08, 0.06), 0.6)
    cx, cy = 56, 86
    slab("case", c, circle(cx, cy, 41.6), 0, 10, case, bevel=5, seg=6, origin=o)
    slab("bezel", c, circle(cx, cy, 39.0), 9, 12, case, bevel=1.6, seg=4, origin=o)
    slab("well", c, circle(cx, cy, 35.6), 10, 12.2, dark, origin=o, smooth=False)
    ox, oy = o
    cylinder("stem", c, (ox + cx, oy + 40, 6), 5.5, 11, (math.pi / 2, 0, 0), case, bevel=0.6)
    cylinder("crown", c, (ox + cx, oy + 31.5, 6), 8.5, 7, (math.pi / 2, 0, 0), case, verts=24, bevel=1.0)
    bpy.ops.mesh.primitive_torus_add(major_radius=11 * S, minor_radius=2.6 * S, major_segments=48, minor_segments=16,
                                     location=W(ox + cx, oy + 17.5, 5))
    bow = bpy.context.active_object
    bow.name = bow.data.name = f"{c.name}.bow"
    for col in bow.users_collection:
        col.objects.unlink(bow)
    c.objects.link(bow)
    bow.data.materials.append(case)
    for p in bow.data.polygons:
        p.use_smooth = True
    a = math.radians(40)
    px, py = cx + 44 * math.sin(a), cy - 44 * math.cos(a)
    cylinder("pusher", c, (ox + px, oy + py, 6), 4.0, 9, (math.pi / 2, 0, -a), case, verts=20, bevel=0.6)


def build_watch_face(c, o):
    enamel = plain("enamel", (0.92, 0.88, 0.76), 0.3)
    ink = plain("ink", (0.08, 0.06, 0.05), 0.6)
    cx = cy = 35
    slab("dial", c, circle(cx, cy, 35.2, 96), 0, 1, enamel, origin=o, smooth=False)
    bands = [(0.24, 0.45, 0.22), (0.86, 0.68, 0.18), (0.82, 0.40, 0.12), (0.62, 0.12, 0.08)]
    for i, rgb in enumerate(bands):
        ring(f"band{i}", c, cx, cy, 27.4, 34.2, i * 90, (i + 1) * 90, 1.1, plain(f"band{i}", rgb, 0.35), o)
    ring("inner", c, cx, cy, 26.9, 27.5, 0, 360, 1.2, ink, o, seg=96)
    ring("outer", c, cx, cy, 34.2, 35.2, 0, 360, 1.2, ink, o, seg=96)
    for i in range(20):
        major = i % 5 == 0
        a = math.radians(i * 18)
        hw = 0.55 if major else 0.38
        r0 = 27.4 if major else 30.4
        pts = []
        for r, s in ((r0, -1), (34.2, -1), (34.2, 1), (r0, 1)):
            pts.append((cx + r * math.sin(a) + s * hw * math.cos(a), cy - r * math.cos(a) + s * hw * math.sin(a)))
        slab(f"tick{i}", c, pts, 1, 1.3, ink, origin=o, smooth=False)
    ox, oy = o
    # The numerals stay clear of the page's word under the 100 (face y 20) and its figure (y 38).
    for label, (tx, ty) in (("100", (35, 13.2)), ("25", (56, 35)), ("50", (35, 56.5)), ("75", (14, 35))):
        text("n" + label, c, label, (ox + tx, oy + ty, 1.3), 7.6, ink, bold=0.22)
    slab("pivot", c, circle(cx, cy, 3.4, 32), 1, 1.8, plain("pivot", (0.06, 0.05, 0.05), 0.35, 0.4), bevel=0.6, origin=o)


def build_watch_hand(c, o):
    steel = plain("blued", (0.10, 0.10, 0.16), 0.3, 0.6)
    pts = [(2, 0.9), (2.55, 20), (2.85, 30), (2.6, 37.4), (1.4, 37.4), (1.15, 30), (1.45, 20)]
    slab("needle", c, pts, 0, 0.6, steel, origin=o, smooth=False)
    slab("hub", c, circle(2, 30, 1.75, 24), 0, 0.8, steel, origin=o, smooth=False)


def build_shelf(c, o):
    """The roster's bookshelf, open at the back so the wall's panelling shows between its two sides and under
    its top, and the shelf board whose lit top edge the spines' feet stand on (screen y 470)."""
    frame = wood("shelf_frame", shade=1.1)
    post = wood("shelf_side", shade=1.1, upright=True)
    # The frame stands 40 px off the wall, so the low lamp casts the top's and the left side's shadow onto it.
    slab("top", c, rounded_rect(18, 6, 951, 16, (2, 2, 2, 2), 3), 0, 40, frame, bevel=4.0, seg=4, origin=o)
    for name, x in (("side_l", 18.0), ("side_r", 953.0)):
        slab(name, c, rounded_rect(x, 22, 16, 424, (0, 0, 0, 0), 1), 0, 40, post, bevel=4.0, seg=4, origin=o)
    slab("board", c, rounded_rect(18, 446, 951, 32, (2, 2, 2, 2), 3), 0, 30, frame, bevel=6.0, seg=5, origin=o)


def build_ribbon(c, o):
    """The last flown log's bookmark: red silk out of the log's foot, riding over the shelf board's edge
    and hanging down its front, the end cut in a swallowtail. Its top is tucked under the spine."""
    ox, oy = o
    cx, half, length, notch, rows = 12.0, 4.5, 76.0, 5.0, 48
    bm = bmesh.new()
    grid = []
    for i in range(rows + 1):
        t = i / rows
        sway = 1.6 * math.sin(t * math.pi * 1.3)
        twist = 0.45 * math.sin(t * math.pi * 2.2)
        # The board's edge lies at frame y 8 to 14: the ribbon rides highest there, then hangs lower.
        row = []
        for s in (-1, 0, 1):
            y = length * t - (notch * t if s == 0 else 0.0)
            z = 2.0 + 2.5 * math.exp(-((y - 11.0) / 5.0) ** 2) + 0.6 * (1 - t) + s * twist
            row.append(bm.verts.new(W(ox + cx + sway + s * half, oy + y, z)))
        grid.append(row)
    for i in range(rows):
        for j in range(2):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0:
            f.normal_flip()
    me = bpy.data.meshes.new(f"{c.name}.silk")
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(me.name, me)
    c.objects.link(ob)
    me.materials.append(silk("silk"))


# ---------------------------------------------------------------- the rest of the slots

def ink(name, rgb, alpha=1.0, grain=0.0, rough=0.7):
    """Printed or stamped ink, `alpha` opaque; `grain` breaks it up the way a rubber stamp's ink lies."""
    m, nt, bsdf = node_mat(name)
    bsdf.inputs["Base Color"].default_value = srgb(*rgb)
    bsdf.inputs["Roughness"].default_value = rough
    if grain > 0:
        speck = noise(nt, coords(nt), 160.0, 3.0, 0.6)
        a = ramp(nt, speck, [(0.3, (1 - grain, 0, 0, 1)), (0.55, (1.0, 0, 0, 1))])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(a, sep.inputs[0])
        nt.links.new(math_node(nt, "MULTIPLY", sep.outputs[0], alpha), bsdf.inputs["Alpha"])
    elif alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
    return m


def blueprint_paper(name, worn):
    """Cyanotype paper: a deep blue, mottled and faded paler toward handled edges."""
    m, nt, bsdf = node_mat(name)
    v = coords(nt)
    base = BLUEPRINT
    mottle = noise(nt, v, 3.0, 6.0, 0.6)
    fib = noise(nt, v, 90.0, 4.0, 0.7)
    col = ramp(nt, mottle, [(0.3, srgb(base[0] * 0.82, base[1] * 0.84, base[2] * 0.86)), (0.5, srgb(*base)),
                            (0.75, srgb(base[0] * 1.12, base[1] * 1.08, base[2] * 1.05))])
    x0, y0, x1, y1 = worn
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(v, sep.inputs[0])
    d = math_node(nt, "MINIMUM", math_node(nt, "MINIMUM", math_node(nt, "SUBTRACT", sep.outputs["X"], x0),
                                             math_node(nt, "SUBTRACT", x1, sep.outputs["X"])),
                  math_node(nt, "MINIMUM", math_node(nt, "SUBTRACT", y0, sep.outputs["Y"]), math_node(nt, "SUBTRACT", sep.outputs["Y"], y1)))
    d = math_node(nt, "ADD", d, math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", noise(nt, v, 20.0, 4.0, 0.6), 0.5), 0.08))
    fade = math_node(nt, "SUBTRACT", 1.0, math_node(nt, "DIVIDE", d, 0.10, clamp=True))
    col = mix_col(nt, math_node(nt, "MULTIPLY", math_node(nt, "POWER", fade, 1.5), 0.45), col, srgb(0.36, 0.48, 0.58))
    col = times(nt, col, math_node(nt, "ADD", math_node(nt, "MULTIPLY", fib, 0.08), 0.96))
    nt.links.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85
    nt.links.new(bump(nt, fib, 0.05), bsdf.inputs["Normal"])
    return m


def hardboard(name):
    """The clipboard's pressed board: brown, finely speckled, a little sheen, rubbed paler in places."""
    m, nt, bsdf = node_mat(name)
    v = coords(nt)
    mottle = noise(nt, v, 6.0, 4.0, 0.5)
    speck = noise(nt, v, 140.0, 3.0, 0.6)
    col = ramp(nt, mottle, [(0.3, srgb(0.31, 0.19, 0.10)), (0.55, srgb(0.37, 0.23, 0.12)), (0.75, srgb(0.42, 0.27, 0.14))])
    col = mix_col(nt, math_node(nt, "MULTIPLY", math_node(nt, "SUBTRACT", speck, 0.55, clamp=True), 3.0, clamp=True), col,
                  srgb(0.16, 0.09, 0.05))
    nt.links.new(col, bsdf.inputs["Base Color"])
    nt.links.new(math_node(nt, "ADD", math_node(nt, "MULTIPLY", mottle, 0.25), 0.35), bsdf.inputs["Roughness"])
    nt.links.new(bump(nt, speck, 0.06), bsdf.inputs["Normal"])
    return m


def strip(name, coll, p0, p1, width, z, mat, origin):
    """A flat band `width` px wide from p0 to p1 (frame pixels) at height z: a ruled or chalked line."""
    (ax, ay), (bx, by) = p0, p1
    length = math.hypot(bx - ax, by - ay)
    nx, ny = -(by - ay) / length * width / 2, (bx - ax) / length * width / 2
    return sheet(name, coll, [(ax + nx, ay + ny), (bx + nx, by + ny), (bx - nx, by - ny), (ax - nx, ay - ny)], z, mat, origin)


def outline(name, coll, pts, width, z, mat, origin, closed=True):
    """A polyline of bands through pts, one mesh."""
    obs = [strip(f"{name}{i}", coll, pts[i], pts[(i + 1) % len(pts)], width, z, mat, origin)
           for i in range(len(pts) if closed else len(pts) - 1)
           if math.dist(pts[i], pts[(i + 1) % len(pts)]) > 1e-4]
    return join(obs, f"{coll.name}.{name}")


def join(obs, name):
    for ob in bpy.data.objects:
        ob.select_set(False)
    for ob in obs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.object.join()
    obs[0].name = obs[0].data.name = name
    return obs[0]


def rect_pts(x, y, w, h):
    return [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]


def frame_slabs(name, coll, outer, inner, z0, z1, mat, origin):
    """A flat frame: the outer rectangle less the inner, as four slabs."""
    ox0, oy0, ow, oh = outer
    ix0, iy0, iw, ih = inner
    for i, (x, y, w, h) in enumerate(((ox0, oy0, ow, iy0 - oy0), (ox0, iy0 + ih, ow, oy0 + oh - iy0 - ih),
                                       (ox0, iy0, ix0 - ox0, ih), (ix0 + iw, iy0, ox0 + ow - ix0 - iw, ih))):
        slab(f"{name}{i}", coll, rounded_rect(x, y, w, h, (0, 0, 0, 0), 1), z0, z1, mat, origin=origin, smooth=False)


def sphere(name, coll, at, radius, squash, mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, radius=radius * S, location=W(*at))
    ob = bpy.context.active_object
    ob.scale = (1, 1, squash)
    ob.name = ob.data.name = f"{coll.name}.{name}"
    for col in ob.users_collection:
        col.objects.unlink(ob)
    coll.objects.link(ob)
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def profile_bar(name, coll, x0, x1, y0, y1, zf, mat, origin, n=40, bevel=0.0):
    """A bar from y0 to y1 whose cross-section across x0..x1 is the height zf(u), u running 0 to 1: a book's
    rounded spine, seen from the front."""
    ox, oy = origin
    bm = bmesh.new()
    rows = []
    for y in (y0, y1):
        top = [bm.verts.new(W(ox + x0 + (x1 - x0) * i / n, oy + y, zf(i / n))) for i in range(n + 1)]
        foot = [bm.verts.new(W(ox + x1, oy + y, 0)), bm.verts.new(W(ox + x0, oy + y, 0))]
        rows.append((top, foot))
    (ta, fa), (tb, fb) = rows
    for i in range(n):
        bm.faces.new((ta[i], ta[i + 1], tb[i + 1], tb[i]))
    bm.faces.new((ta[0], tb[0], fb[1], fa[1]))
    bm.faces.new((ta[n], fa[0], fb[0], tb[n]))
    bm.faces.new((fa[1], fa[0], fb[0], fb[1]))
    bm.faces.new(ta + fa)
    bm.faces.new(list(reversed(tb + fb)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(f"{coll.name}.{name}")
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = abs(p.normal.z) > 0.05 and abs(p.normal.y) < 0.5
    ob = bpy.data.objects.new(me.name, me)
    coll.objects.link(ob)
    me.materials.append(mat)
    if bevel > 0:
        mod = ob.modifiers.new("bevel", "BEVEL")
        mod.width = bevel * S
        mod.segments = 3
        mod.limit_method = "ANGLE"
    return ob


def build_spine(c, o, frame):
    """A closed log standing spine out: the open log's leather rounded over the spine, raised bands at head and
    tail with gilt fillets beside them, and the label the game writes the name down: a brass plate for a gang
    (frame 0), bare paper on paler leather for the blank log (frame 1). The label's face is flat."""
    blank = frame == 1
    tag = "blank" if blank else "gang"
    lea = leather(f"spine_leather_{tag}", base=(0.52, 0.38, 0.24) if blank else (0.29, 0.135, 0.065),
                  round_x=((o[0] + 50) * S, 42 * S))
    gilt = brass(f"spine_gilt_{tag}", base=(0.75, 0.58, 0.30), rough=0.4, tarnish=0.2)
    x0, x1, y0, y1 = 8.0, 92.0, 6.0, 406.0

    def crown(u):
        return 1.0 + 11.0 * max(0.0, 1.0 - (2 * u - 1) ** 2) ** 0.5

    profile_bar("leather", c, x0, x1, y0, y1, crown, lea, o, bevel=1.5)
    for i, top in enumerate((22.0, 40.0, 360.0, 378.0)):
        profile_bar(f"band{i}", c, x0 + 0.3, x1 - 0.3, top, top + 6.0, lambda u: crown(u) + 2.6, lea, o, bevel=2.4)
    for i, top in enumerate((31.5, 49.5, 56.5, 355.0, 369.5, 387.5)):
        profile_bar(f"fillet{i}", c, x0 + 3, x1 - 3, top, top + 1.0, lambda u: crown(u) + 0.12, gilt, o)
    label = (28.0, 66.0, 44.0, 280.0)
    slab("label_rim", c, rounded_rect(label[0] - 1.5, label[1] - 1.5, label[2] + 3, label[3] + 3, (2.5,) * 4), 11.6, 12.6, gilt,
         bevel=0.5, origin=o)
    if blank:
        face = paper("spine_label", base=(0.93, 0.90, 0.80), fibre=0.06)
        slab("label", c, rounded_rect(*label, (1, 1, 1, 1)), 12.0, 12.9, face, bevel=0.3, origin=o)
    else:
        face = brass("spine_plate", base=(0.86, 0.68, 0.38), rough=0.22, tarnish=0.25)
        slab("label", c, rounded_rect(*label, (2, 2, 2, 2)), 12.0, 13.6, face, bevel=1.2, seg=4, origin=o)


def build_leaf(c, o):
    """A loose leaf of the log, as the page turn lifts it: the page's paper, shaded toward its gutter at the left."""
    mat = paper("leaf_paper", spine_x=(o[0] + 14) * S, gutter=(0.30, 0.5), fore_x=(o[0] + 406) * S)
    sheet("leaf", c, rounded_rect(14, 14, 392, 462, (0, 1, 1, 0), 2), 3.0, mat, origin=o)


def build_rail(c, o):
    """The rail across the top: a dark wooden batten with a brass strip along its foot and brass dividers between
    the gang, the tabs and the cash."""
    w = 1067.0
    batten = wood("rail_wood", shade=0.55)
    trim = brass("rail_brass", base=(0.80, 0.62, 0.34), rough=0.28, tarnish=0.4)
    slab("batten", c, rounded_rect(-4, -4, w + 8, 49.5, (0, 0, 0, 0), 1), 0, 6, batten, bevel=1.5, origin=o)
    slab("trim", c, rounded_rect(-4, 43.2, w + 8, 3.8, (0, 0, 0, 0), 1), 5.0, 7.0, trim, bevel=0.8, origin=o)
    for x in (142.0, 889.0):
        slab(f"divider{int(x)}", c, rounded_rect(x - 1.2, 4, 2.4, 38, (1.2,) * 4), 5.0, 6.8, trim, bevel=0.5, origin=o)
        for y in (4.5, 41.0):
            sphere(f"screw{int(x)}_{int(y)}", c, (o[0] + x, o[1] + y, 6.5), 1.8, 0.5, trim)


def build_telegram(c, o):
    """A telegram form: buff paper folded once across, its edges handled."""
    return paper_sheet(c, o, "telegram_paper", (8, 8, 197, 92), (0.93, 0.86, 0.56), 0.10, (48, 24),
                       [((106, 8), (104, 100), -1.4, 3.0)])


def build_tag(c, o):
    """A string tag of manila card. The page stretches its middle (frame y 40 to 117), so nothing on it changes
    down the card there: no cockle, no fold, faint fibres."""
    ox, oy = o
    mat = paper("tag_card", base=(0.93, 0.88, 0.74), fibre=0.03, worn=((ox + 20) * S, -(oy + 20) * S, (ox + 215) * S, -(oy + 137) * S))
    slab("card", c, rounded_rect(20, 20, 195, 117, (4, 4, 4, 4)), 0, 1.0, mat, bevel=0.4, origin=o)


def build_port_pin(c, o, frame):
    """A map tack: red away, blue here; a picked tack has a brass rim."""
    here, picked = frame % 2 == 1, frame >= 2
    enamel = plain(f"tack_{frame}", (0.20, 0.32, 0.62) if here else (0.66, 0.16, 0.12), 0.25)
    if picked:
        slab("rim", c, rounded_rect(0.4, 0.4, 12.2, 12.2, (3,) * 4), 0, 2.0, brass(f"tack_rim_{frame}", base=(0.90, 0.72, 0.40), rough=0.22),
             bevel=0.6, origin=o)
        slab("tack", c, rounded_rect(2.2, 2.2, 8.6, 8.6, (2,) * 4), 0, 3.0, enamel, bevel=1.0, origin=o)
    else:
        slab("tack", c, rounded_rect(1.0, 1.0, 11.0, 11.0, (2.5,) * 4), 0, 3.0, enamel, bevel=1.2, origin=o)


def build_sortie_sheet(c, o):
    """The sortie chart's paper round the map window: the grid's letters in its margin, the neat line, the grid
    and a compass rose over the window, which stays clear for the map."""
    ox, oy = o
    paper_mat = paper("chart_paper", base=(0.93, 0.90, 0.78), fibre=0.08, worn=((ox + 16) * S, -(oy + 16) * S, (ox + 600) * S, -(oy + 450) * S))
    frame_slabs("paper", c, (16, 16, 584, 434), (28, 28, 560, 410), 0, 0.8, paper_mat, o)
    dark = ink("chart_ink", (0.12, 0.09, 0.07))
    brown = ink("chart_letters", (0.34, 0.25, 0.14))
    grid = ink("chart_grid", (0.30, 0.46, 0.56), alpha=0.35)
    k = 584 / 700.8
    outline("neat", c, rect_pts(27.4, 27.4, 561.2, 411.2), 1.2, 0.85, dark, o)
    for i in range(1, 7):
        strip(f"grid_x{i}", c, (16 + 100 * i * k, 28.6), (16 + 100 * i * k, 437.4), 0.8, 0.3, grid, o)
    for i in range(1, 5):
        strip(f"grid_y{i}", c, (28.6, 16 + 100 * i * k), (587.4, 16 + 100 * i * k), 0.8, 0.3, grid, o)
    for i, letter in enumerate("ABCDEFG"):
        text(f"col_{letter}", c, letter, (ox + 16 + (100 * i + 50) * k, oy + 22.2, 0.9), 7.5, brown, bold=0.25)
    for i in range(5):
        text(f"row_{i + 1}", c, str(i + 1), (ox + 21.8, oy + 16 + (100 * i + 50) * k, 0.9), 7.5, brown, bold=0.25)
    cx, cy = 16 + 640 * k, 16 + 76 * k
    ring("rose", c, cx, cy, 19.6, 20.4, 0, 360, 0.9, dark, o, seg=96)
    for half, frac in ((-1, 1.0), (1, 0.6)):
        slab(f"needle{half}", c, [(cx, cy + half * 25 * k * frac), (cx + 5 * k, cy), (cx - 5 * k, cy)], 0.9, 1.3, dark, origin=o, smooth=False)
    text("rose_N", c, "N", (ox + cx, oy + cy - 29 * k, 0.9), 7.5, dark, bold=0.25)


def build_sortie_title(c, o):
    """The chart's title card: card stock ruled with a heavy and a fine line, blank for the place's name."""
    ox, oy = o
    card = paper("title_card", base=(0.93, 0.90, 0.78), fibre=0.06, worn=((ox + 6) * S, -(oy + 6) * S, (ox + 186) * S, -(oy + 62.7) * S))
    slab("card", c, rounded_rect(6, 6, 180, 56.7, (0.8,) * 4), 0, 1.2, card, bevel=0.3, origin=o)
    dark = ink("title_ink", (0.12, 0.09, 0.07))
    outline("rule_outer", c, rect_pts(6.6, 6.6, 178.8, 55.5), 1.25, 1.25, dark, o)
    outline("rule_inner", c, rect_pts(9.3, 9.3, 173.4, 50.0), 0.6, 1.25, dark, o)


def build_sortie_roll(c, o):
    """The chart's rolled end standing along the sheet's right edge, the paper's lip at its left."""
    mat = paper("roll_paper", base=(0.93, 0.90, 0.78), fibre=0.08)
    cylinder("roll", c, (o[0] + 23.5, o[1] + 234.5, 12.5), 12.5, 447, (math.pi / 2, 0, 0), mat, verts=48, bevel=1.2)


def build_pin(c, o, slot):
    """A map pin's round head, blue for an objective and red for a threat, its number written on it. Its sheen is
    broad and soft: a sharp highlight beside the number reads as a mark."""
    rgb = (0.17, 0.29, 0.45) if slot == "pin_objective" else (0.64, 0.17, 0.12)
    sphere("head", c, (o[0] + 19, o[1] + 19, 2.2), 10.8, 0.55, plain(f"{slot}_lacquer", rgb, 0.45))


def build_stamp(c, o, slot):
    """A rubber stamp's impression, the ink broken where the stamp lay light."""
    met = slot == "stamp_met"
    w = 52.0 if met else 76.0
    mat = ink(f"{slot}_ink", (0.22, 0.42, 0.24) if met else (0.66, 0.15, 0.12), alpha=0.92, grain=0.65)
    outline("box", c, rect_pts(1.2, 1.2, w - 2.4, 21.6), 1.6, 0.2, mat, o)
    text("word", c, "MET" if met else "MISSED", (o[0] + w / 2, o[1] + 12.4, 0.2), 12.5, mat, bold=0.4)


def build_orders(c, o):
    """The orders slip: typing paper folded in three for the envelope and opened flat, its edges handled."""
    return paper_sheet(c, o, "orders_paper", (8, 8, 392, 467), (0.94, 0.91, 0.82), 0.10, (98, 116),
                       [((8, 164), (400, 162), -1.6, 4.0), ((8, 320), (400, 321), 1.2, 4.0)], cockle=0.4)


def build_clipboard(c, o):
    """The clipboard: a pressed board with rounded corners, the clip its own slot."""
    slab("board", c, rounded_rect(20, 20, 403, 477, (8,) * 4, 6), 0, 4.5, hardboard("clipboard_board"), bevel=1.6, seg=4, origin=o)


def build_clip(c, o):
    """The clipboard's brass clip: a pressed plate with a rib, its hinge rolled along the top and two rivets."""
    ox, oy = o
    metal = brass("clip_brass", base=(0.80, 0.63, 0.36), rough=0.24, tarnish=0.35)
    slab("plate", c, rounded_rect(6.5, 15, 107.3, 29, (2, 2, 7, 7), 6), 0, 2.4, metal, bevel=1.0, origin=o)
    slab("rib", c, rounded_rect(24, 25, 72, 11, (5.5,) * 4, 6), 2.0, 3.6, metal, bevel=1.4, seg=4, origin=o)
    cylinder("hinge", c, (ox + 60.15, oy + 12.5, 5.0), 5.0, 104, (0, math.pi / 2, 0), metal, verts=32, bevel=0.6)
    for x in (15.0, 105.3):
        sphere(f"rivet{int(x)}", c, (ox + x, oy + 31, 2.2), 2.6, 0.55, metal)


def build_form(c, o, slot):
    """A sheet on the clipboard, white or a buff chit, flat for the writing."""
    base = (0.93, 0.86, 0.64) if slot == "sheet_chit" else (0.95, 0.92, 0.84)
    return paper_sheet(c, o, f"{slot}_paper", (4, 4, 383.3, 441.7), base, 0.07, (40, 46), [], cockle=0.15, z0=1.0, radius=0.8)


def build_blueprint(c, o):
    """The refit's blueprint: cyanotype paper with a faint grid, the neat line, two title blocks and the weight bar's
    box drawn in white."""
    ox, oy = o
    paper_mat = blueprint_paper("blueprint_paper", ((ox + 16) * S, -(oy + 16) * S, (ox + 600) * S, -(oy + 450) * S))
    slab("paper", c, rounded_rect(16, 16, 584, 434, (1.5,) * 4), 0, 0.8, paper_mat, bevel=0.3, origin=o)
    grid = ink("bp_grid", (0.90, 0.93, 0.96), alpha=0.12)
    chalk = ink("bp_chalk", (0.90, 0.93, 0.96), alpha=0.92)
    k = 584 / 700.8
    for i in range(1, 14):
        strip(f"grid_x{i}", c, (16 + 50 * i * k, 16.5), (16 + 50 * i * k, 449.5), 0.8, 0.85, grid, o)
    for i in range(1, 10):
        strip(f"grid_y{i}", c, (16.5, 16 + 50 * i * k), (599.5, 16 + 50 * i * k), 0.8, 0.85, grid, o)
    outline("neat", c, rect_pts(27.67, 27.67, 560.67, 410.67), 1.25, 0.95, chalk, o)
    for i, (x, y, w, h) in enumerate(((39.33, 376, 175, 50), (401, 376, 175, 50))):
        sheet(f"title_ground{i}", c, rect_pts(x, y, w, h), 0.9, paper_mat, o)
        outline(f"title{i}", c, rect_pts(x, y, w, h), 1.25, 0.95, chalk, o)
    outline("weight_bar", c, rect_pts(417.67, 415.17, 141.67, 5), 0.83, 0.95, chalk, o)


def build_slot_pin(c, o, frame):
    """A refit's slot pin: an enamel button in a brass rim, white off and yellow while lit."""
    rgb = (0.95, 0.80, 0.40) if frame == 1 else (0.90, 0.93, 0.95)
    rim = brass(f"slot_rim_{frame}", base=(0.80, 0.62, 0.34), rough=0.25, tarnish=0.3)
    slab("rim", c, circle(20, 20, 11, 64), 0, 2.4, rim, bevel=0.8, origin=o)
    sphere("button", c, (o[0] + 20, o[1] + 20, 2.0), 9.6, 0.28, plain(f"slot_enamel_{frame}", rgb, 0.3))


def build_swatch_frame(c, o):
    """A gilt frame round a paint swatch, the swatch's window clear."""
    frame_slabs("gilt", c, (0.4, 0.4, 36.2, 27.2), (2.4, 2.4, 32.2, 23.2), 0, 1.4, brass("swatch_gilt", base=(0.86, 0.68, 0.38), rough=0.25), o)


def clip_poly(poly, rect):
    """Sutherland-Hodgman: a convex polygon clipped to the rectangle (x, y, width, height)."""
    x, y, w, h = rect
    edges = [(lambda p: p[0] >= x, lambda a, b: (x, a[1] + (b[1] - a[1]) * (x - a[0]) / (b[0] - a[0]))),
             (lambda p: p[0] <= x + w, lambda a, b: (x + w, a[1] + (b[1] - a[1]) * (x + w - a[0]) / (b[0] - a[0]))),
             (lambda p: p[1] >= y, lambda a, b: (a[0] + (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]), y)),
             (lambda p: p[1] <= y + h, lambda a, b: (a[0] + (b[0] - a[0]) * (y + h - a[1]) / (b[1] - a[1]), y + h))]
    for inside, cut in edges:
        out = []
        for i, b in enumerate(poly):
            a = poly[i - 1]
            if inside(b):
                if not inside(a):
                    out.append(cut(a, b))
                out.append(b)
            elif inside(a):
                out.append(cut(a, b))
        poly = out
    return poly


def ship_pt(p):
    """A point of the prototype's 640x204 airship drawing in the cutaway's frame (its "ship" rectangle)."""
    return (15.5 + p[0] * 326 / 640, 15.5 + p[1] * 104 / 204)


def compartments(module=None):
    """Each compartment's outline clipped to the hull, in frame pixels, with its module: every one or module's."""
    cx, cy, rx, ry = HULL
    hull = [(cx + rx * math.cos(2 * math.pi * i / 160), cy + ry * math.sin(2 * math.pi * i / 160)) for i in range(160)]
    return [(m, [ship_pt(p) for p in clip_poly(hull, (x, y, w, h))]) for m, x, y, w, h in COMPARTMENTS if module in (None, m)]


def build_cutaway(c, o):
    """The zeppelin's cutaway on a card of blueprint paper: the hull, the tail and the gondolas in white, each
    module's compartments washed in its colour."""
    ox, oy = o
    card = blueprint_paper("cutaway_paper", ((ox + 8) * S, -(oy + 8) * S, (ox + 349) * S, -(oy + 127) * S))
    slab("card", c, rounded_rect(8, 8, 341, 119, (1,) * 4), 0, 0.8, card, bevel=0.3, origin=o)
    chalk = ink("cutaway_chalk", (0.90, 0.93, 0.96), alpha=0.95)
    for i, (m, pts) in enumerate(compartments()):
        wash = tuple(0.45 * MODULE_COLOURS[m][j] + 0.55 * BLUEPRINT[j] for j in range(3))
        sheet(f"cell{i}", c, pts, 0.85, plain(f"cell{i}_wash", wash, 0.85), o)
        outline(f"cell_line{i}", c, pts, 0.5, 0.9, chalk, o)
    cx, cy, rx, ry = HULL
    outline("hull", c, [ship_pt((cx + rx * math.cos(2 * math.pi * i / 160), cy + ry * math.sin(2 * math.pi * i / 160))) for i in range(160)],
            1.27, 0.95, chalk, o)
    outline("tail", c, [ship_pt(p) for p in ((46, 58), (4, 20), (4, 170), (46, 132))], 1.27, 0.95, chalk, o)
    for i, (x, y, w, h) in enumerate(((470, 175, 92, 20), (150, 177, 46, 14), (300, 177, 46, 14))):
        outline(f"gondola{i}", c, [ship_pt(p) for p in rounded_rect(x, y, w, h, (7,) * 4, 6)], 1.27, 0.95, chalk, o)


def build_highlight(c, o, frame):
    """Module `frame`'s compartments in its full colour with a heavy white edge, laid over the cutaway."""
    chalk = ink(f"highlight_chalk_{frame}", (0.92, 0.95, 0.97))
    for i, (m, pts) in enumerate(compartments(frame)):
        sheet(f"cell{i}", c, pts, 1.0, plain(f"highlight_{frame}_{i}", MODULE_COLOURS[m], 0.8), o)
        outline(f"edge{i}", c, pts, 2.0, 1.05, chalk, o)


# ---------------------------------------------------------------- scene, lights, render

# ---------------------------------------------------------------- the strips

def grid_sheet(name, coll, x0, y0, w, h, nu, nv, mat):
    """A flat sheet over (x0, y0, w, h) screen pixels at height 0, cut nu by nv. Its UVs hold each vertex's resting
    world place, so a uv paper keeps its grain and shading on the sheet as a pose bends it. Answers the object and
    each vertex's resting (x, y)."""
    me = bpy.data.meshes.new(f"{coll.name}.{name}")
    rest = [(x0 + w * i / nu, y0 + h * j / nv) for j in range(nv + 1) for i in range(nu + 1)]
    row = nu + 1
    faces = [(j * row + i, (j + 1) * row + i, (j + 1) * row + i + 1, j * row + i + 1) for j in range(nv) for i in range(nu)]
    me.from_pydata([tuple(W(x, y)) for x, y in rest], [], faces)
    layer = me.uv_layers.new(name="rest")
    for loop in me.loops:
        x, y = rest[loop.vertex_index]
        layer.data[loop.index].uv = (x * S, -y * S)
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(me.name, me)
    coll.objects.link(ob)
    me.materials.append(mat)
    return ob, rest


def built(coll, build):
    """The objects build() adds to coll."""
    before = set(coll.objects)
    build()
    return [ob for ob in coll.objects if ob not in before]


def hang(obs, pivot, rest):
    """Hangs obs, built where the pivot's turn of `rest` radians about Y puts them, on the pivot."""
    inverse = (Matrix.Translation(pivot.location) @ Matrix.Rotation(rest, 4, "Y")).inverted()
    for ob in obs:
        ob.parent = pivot
        ob.matrix_parent_inverse = inverse


def catch(obs):
    """The still art a strip moves over, as shadow catchers: unseen, it takes the strip's shadow at its own height."""
    for ob in obs:
        ob.is_shadow_catcher = True


def build_cover_face(c):
    """The closed log's outside on the left board's underside, laid where it lies once the half is turned shut over
    the right half: the cover slot (build_cover) stretched as the flying cover is drawn, its 125x163 body onto the
    half's 409x494 (CareerLogbookChrome.ComposeCover), so the landed flight hands over to the strip unseen. Its
    leather, spine band, gilt tooling, plate and corners are the cover's, their heights a little deeper."""
    sx, sy = 409.0 / 125.0, 494.0 / 163.0
    z = 2 * HINGE_Z

    def face(pts):
        return [(SPINE_X + (x - 24) * sx, 79.0 + (y - 24) * sy) for x, y in pts]

    lea = leather("leather_cover_face")
    spine = leather("leather_spine_face", base=(0.26, 0.12, 0.055))
    br = brass("brass_plate_face", base=(0.86, 0.68, 0.38), rough=0.22, tarnish=0.25)
    gilt = brass("gilt_face", base=(0.75, 0.58, 0.30), rough=0.4, tarnish=0.2)
    slab("face_leather", c, face(rounded_rect(24, 24, 122, 160, (2, 7, 7, 2))), z - 0.4, z + 1.2, lea, bevel=2.0)
    # The spine band stands proud, over the board's own roll at the spine.
    slab("face_spine", c, face(rounded_rect(24, 24, 12, 160, (2, 1, 1, 2))), z - 0.4, z + 6.0, spine, bevel=6.0, seg=5)
    top = z + 1.2
    for x0, y0, w, h in ((44, 32, 94, 1.2), (44, 175.8, 94, 1.2), (44, 32, 1.2, 145), (136.8, 32, 1.2, 145)):
        slab("face_tooling", c, face(rounded_rect(x0, y0, w, h, (0, 0, 0, 0), 1)), top - 0.2, top + 0.4, gilt, smooth=False)
    slab("face_plate_rim", c, face(rounded_rect(36.5, 84.5, 100, 42, (2.5,) * 4)), top - 0.1, top + 1.6, gilt, bevel=1.6)
    slab("face_plate", c, face(rounded_rect(38.5, 86.5, 96, 38, (2,) * 4)), top + 0.6, top + 5.0, br, bevel=4.5, seg=5)
    for at_top in (True, False):
        slab("face_corner", c, face(corner_piece(146, 24 if at_top else 184, -1, 1 if at_top else -1, 7, 20)), top - 0.1, top + 1.6,
             gilt, bevel=1.6)


def build_log_open(c, o):
    """The log opening on its spine: the open log's left half (its board, leaves and page) turns from shut over the
    right half, outside up, to open. The right half is the still art under it. Answers the pose for a share of it."""
    pivot = bpy.data.objects.new(f"{c.name}.spine", None)
    c.objects.link(pivot)
    pivot.location = W(SPINE_X, BOOK_YC, HINGE_Z)
    hang(built(c, lambda: (build_board(c, ORIGIN["log_board_left"], False), build_page(c, ORIGIN["page_left"], False))), pivot, 0.0)
    hang(built(c, lambda: build_cover_face(c)), pivot, math.pi)
    catch(built(c, lambda: (build_board(c, ORIGIN["log_board_right"], True), build_page(c, ORIGIN["page_right"], True))))

    def pose(share):
        pivot.rotation_euler = (0.0, math.pi * (1.0 - share), 0.0)
    return pose


# How far a turning leaf's spine end leads its fore-edge, in radians at the turn's middle. TUNE.
LEAF_LAG = 0.42


def build_leaf_turn(c, o):
    """A leaf turning from the right page to the left over the spine, its spine end leading and its fore-edge
    trailing, so it bows. A turn back plays the strip backward. The pages are the still art under it."""
    length = 392.0
    mat = paper("leaf_turn_paper", spine_x=SPINE_X * S, gutter=(0.30, 0.5), fore_x=(SPINE_X + length) * S, uv=True)
    ob, rest = grid_sheet("leaf", c, SPINE_X, 95.0, length, 462.0, 96, 4, mat)
    catch(built(c, lambda: [f(c, ORIGIN[n], r) for f, n, r in ((build_board, "log_board_left", False), (build_board, "log_board_right", True),
                                                                 (build_page, "page_left", False), (build_page, "page_right", True))]))
    steps = 400

    def pose(share):
        theta = math.pi * share
        lag = LEAF_LAG * math.sin(theta)
        # The leaf's line across the book, walked from the spine: each step turned theta, the spine end more.
        line, x, z = [(0.0, 0.0)], 0.0, 0.0
        for k in range(steps):
            a = min(math.pi, max(0.0, theta + lag * (1.0 - 2.0 * (k + 0.5) / steps)))
            x, z = x + math.cos(a) * length / steps, z + math.sin(a) * length / steps
            line.append((x, z))
        for v, (rx, ry) in zip(ob.data.vertices, rest):
            lx, lz = line[min(steps, round((rx - SPINE_X) / length * steps))]
            v.co = W(SPINE_X + lx, ry, HINGE_Z + 0.5 + lz)
        ob.data.update()
    return pose


# The clipboard's top sheet (sheet_blank's body on the board) and the clip's foot, the line it turns up over.
FLIP_SHEET = (647.0, 83.0, 383.3, 441.7)
CLIP_FOOT = 88.0

# How far the turned sheet ends over the clip (radians), and how far its hinge end leads its foot at the turn's middle. TUNE.
FLIP_END = math.radians(176.0)
FLIP_LAG = 0.35


def build_sheet_flip(c, o):
    """The clipboard's top sheet turning up over the clip like a page, hinged at the clip's foot, its hinge end leading so
    it bows, and folded back over the clip at the end, where its back stays. Laying it back plays the strip backward."""
    x0, y0, w, h = FLIP_SHEET
    worn = (x0 * S, -y0 * S, (x0 + w) * S, -(y0 + h) * S)
    mat = paper("sheet_flip_paper", base=(0.95, 0.92, 0.84), fibre=0.07, worn=worn, uv=True)
    length = y0 + h - CLIP_FOOT
    ob, rest = grid_sheet("sheet", c, x0, CLIP_FOOT, w, length, 8, 160, mat)
    steps = 400

    def pose(share):
        # Past upright the sheet is mostly above the frame, so it lingers where it rises and hurries over the top.
        theta = FLIP_END * share ** 1.6
        lag = FLIP_LAG * math.sin(theta)
        # The sheet's line from the clip's foot toward its own foot, down the screen at rest, each step turned up theta.
        line, y, z = [(0.0, 0.0)], 0.0, 0.0
        for k in range(steps):
            a = min(math.pi, max(0.0, theta + lag * (1.0 - 2.0 * (k + 0.5) / steps)))
            y, z = y + math.cos(a) * length / steps, z + math.sin(a) * length / steps
            line.append((y, z))
        for v, (rx, ry) in zip(ob.data.vertices, rest):
            ly, lz = line[min(steps, round((ry - CLIP_FOOT) / length * steps))]
            v.co = W(rx, CLIP_FOOT + ly, 1.0 + lz)
        ob.data.update()
    return pose

def setup_scene(samples, threads):
    sc = bpy.context.scene
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    r = sc.render
    try:
        r.engine = "CYCLES"
    except TypeError as e:
        raise SystemExit(f"LOGBOOK no Cycles: {e}")
    sc.cycles.device = "CPU"
    sc.cycles.samples = samples
    sc.cycles.seed = 7
    sc.cycles.use_denoising = True
    sc.cycles.filter_width = 1.0
    if threads > 0:
        r.threads_mode = "FIXED"
        r.threads = threads
    r.resolution_percentage = 100
    r.pixel_aspect_x = r.pixel_aspect_y = 1.0
    r.use_file_extension = False
    for prop in dir(r):
        if prop.startswith("use_stamp"):
            try:
                setattr(r, prop, False)
            except (AttributeError, TypeError):
                pass
    im = r.image_settings
    im.file_format = "PNG"
    im.color_depth = "8"
    im.compression = 100
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    sc.view_settings.exposure = 0.0

    # The world: dim warm ambient for diffuse light, a brighter warm sky for what metal reflects.
    world = bpy.data.worlds.new("room")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    dim = nt.nodes.new("ShaderNodeBackground")
    dim.inputs["Color"].default_value = srgb(0.55, 0.45, 0.35)
    dim.inputs["Strength"].default_value = 0.22
    # Metal reflects a bright lamp-lit ceiling straight above and a dark room toward the horizon, so a
    # flat brass top shines and its bevels darken.
    sky = nt.nodes.new("ShaderNodeBackground")
    sky.inputs["Color"].default_value = srgb(1.0, 0.93, 0.82)
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    up = nt.nodes.new("ShaderNodeMapRange")
    up.inputs["From Min"].default_value = 0.55
    up.inputs["From Max"].default_value = 1.0
    up.inputs["To Min"].default_value = 0.05
    up.inputs["To Max"].default_value = 0.75
    nt.links.new(sep.outputs["Z"], up.inputs["Value"])
    nt.links.new(up.outputs["Result"], sky.inputs["Strength"])
    lp = nt.nodes.new("ShaderNodeLightPath")
    mix = nt.nodes.new("ShaderNodeMixShader")
    nt.links.new(lp.outputs["Is Glossy Ray"], mix.inputs[0])
    nt.links.new(dim.outputs[0], mix.inputs[1])
    nt.links.new(sky.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs[0])

    # The key: a warm low lamp from the upper left, so every slot's shadow falls the same way.
    sun = bpy.data.lights.new("lamp_key", "SUN")
    sun.energy = 1.35
    sun.color = (1.0, 0.88, 0.72)
    sun.angle = math.radians(9)
    key = bpy.data.objects.new("lamp_key", sun)
    sc.collection.objects.link(key)
    key.rotation_euler = Vector((1.0, -1.15, -1.9)).normalized().to_track_quat("-Z", "Y").to_euler()

    # The pool: a shadowless lamp over the upper middle of the table, falling off toward the edges.
    pool = bpy.data.lights.new("lamp_pool", "AREA")
    pool.energy = 600
    pool.size = 4.0
    pool.color = (1.0, 0.80, 0.60)
    for holder in (pool, getattr(pool, "cycles", None)):
        for attr in ("use_shadow", "cast_shadow"):
            if holder is not None and hasattr(holder, attr):
                setattr(holder, attr, False)
    pob = bpy.data.objects.new("lamp_pool", pool)
    pob.location = W(470, 220, 700)
    pob.visible_glossy = False  # no lamp mirrored in the varnish
    sc.collection.objects.link(pob)

    catcher_me = bpy.data.meshes.new("catcher")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=20)
    bm.to_mesh(catcher_me)
    bm.free()
    catcher = bpy.data.objects.new("catcher", catcher_me)
    catcher.location = W(533, 300, 0)
    catcher.is_shadow_catcher = True
    sc.collection.objects.link(catcher)

    cam_data = bpy.data.cameras.new("cam")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("cam", cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam, catcher


def clear_haze(path, floor=6):
    """Zero the faint alpha the room's ambient leaves on the shadow catcher far from the object, so
    the ground outside a slot's shadow is clear (LogbookArtTests reads a frame's corner)."""
    import numpy as np
    img = bpy.data.images.load(path, check_existing=False)
    img.alpha_mode = "STRAIGHT"
    px = np.empty(len(img.pixels), dtype=np.float32)
    img.pixels.foreach_get(px)
    rgba = px.reshape(-1, 4)
    rgba[np.round(rgba[:, 3] * 255) <= floor] = 0
    img.pixels.foreach_set(px)
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def stitch(parts, path):
    """Lays the frames' renders left to right in one PNG at path, and removes them."""
    import numpy as np
    rows = []
    for part in parts:
        img = bpy.data.images.load(part, check_existing=False)
        img.alpha_mode = "STRAIGHT"
        px = np.empty(len(img.pixels), dtype=np.float32)
        img.pixels.foreach_get(px)
        rows.append(px.reshape(img.size[1], img.size[0], 4))
        bpy.data.images.remove(img)
        os.remove(part)
    strip_px = np.concatenate(rows, axis=1)
    h, w = strip_px.shape[:2]
    img = bpy.data.images.new("strip", w, h, alpha=True)
    img.alpha_mode = "STRAIGHT"
    img.pixels.foreach_set(strip_px.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {"--out": None, "--json": None, "--blend": None, "--slots": ",".join(SLOTS), "--samples": "96", "--threads": "0"}
    for k, v in zip(argv[::2], argv[1::2]):
        opts[k] = v
    out = opts["--out"]
    if not out:
        raise SystemExit("LOGBOOK pass --out <folder>")
    with open(opts["--json"] or os.path.join(out, "slots.json"), encoding="utf-8") as f:
        doc = json.load(f)
    scale = doc["scale"]
    slots = {s["name"]: s for s in doc["slots"]}
    wanted = [s for s in opts["--slots"].split(",") if s]
    for name in wanted:
        if name not in ORIGIN or name not in slots:
            raise SystemExit(f"LOGBOOK no builder for slot {name}")

    sc, cam, catcher = setup_scene(int(opts["--samples"]), int(opts["--threads"]))
    builders = {
        "table": lambda c, o: build_table(c, o, slots["table"]["width"], slots["table"]["height"]),
        "log_board_left": lambda c, o: build_board(c, o, False),
        "log_board_right": lambda c, o: build_board(c, o, True),
        "page_left": lambda c, o: build_page(c, o, False),
        "page_right": lambda c, o: build_page(c, o, True),
        "cover": build_cover,
        "tab_plate": build_tabs,
        "plaque": build_plaque,
        "note": build_note,
        "watch_case": build_watch_case,
        "watch_face": build_watch_face,
        "watch_hand": build_watch_hand,
        "shelf": build_shelf,
        "ribbon": build_ribbon,
        "leaf": build_leaf,
        "rail": build_rail,
        "telegram": build_telegram,
        "string_tag": build_tag,
        "sortie_sheet": build_sortie_sheet,
        "sortie_title": build_sortie_title,
        "sortie_roll": build_sortie_roll,
        "pin_objective": lambda c, o: build_pin(c, o, "pin_objective"),
        "pin_threat": lambda c, o: build_pin(c, o, "pin_threat"),
        "stamp_met": lambda c, o: build_stamp(c, o, "stamp_met"),
        "stamp_missed": lambda c, o: build_stamp(c, o, "stamp_missed"),
        "orders_slip": build_orders,
        "clipboard": build_clipboard,
        "clipboard_clip": build_clip,
        "sheet_blank": lambda c, o: build_form(c, o, "sheet_blank"),
        "sheet_chit": lambda c, o: build_form(c, o, "sheet_chit"),
        "blueprint": build_blueprint,
        "swatch_frame": build_swatch_frame,
        "zeppelin_cutaway": build_cutaway,
        "wall": lambda c, o: build_wall(c, o, slots["wall"]["width"], slots["wall"]["height"]),
    }
    framed = {"spine": build_spine, "port_pin": build_port_pin, "slot_pin": build_slot_pin, "zeppelin_highlight": build_highlight}
    strips = {"log_open": build_log_open, "leaf_turn": build_leaf_turn, "sheet_flip": build_sheet_flip}
    # The whole scene is built every run, so the saved .blend always holds every object. A framed slot's frames are
    # child collections, one per frame, at the same place; a strip is one rig and its pose.
    colls, frames_of, posers = {}, {}, {}
    for name in SLOTS:
        colls[name] = new_coll(name)
        if name in STRIPS:
            posers[name] = strips[name](colls[name], ORIGIN[name])
            posers[name](0.0)
        elif name in FRAMED:
            frames_of[name] = []
            for k in range(FRAMED[name]):
                child = bpy.data.collections.new(f"{name}#{k}")
                colls[name].children.link(child)
                framed[name](child, ORIGIN[name], k)
                frames_of[name].append(child)
        else:
            builders[name](colls[name], ORIGIN[name])
    if opts["--blend"]:
        bpy.context.preferences.filepaths.save_version = 0  # no .blend1 backup beside it
        bpy.ops.wm.save_as_mainfile(filepath=opts["--blend"], compress=True, check_existing=False)
        print(f"LOGBOOK scene -> {opts['--blend']}", flush=True)

    for name in wanted:
        slot = slots[name]
        w, h, frames = slot["width"], slot["height"], slot["frames"]
        for other, c in colls.items():
            c.hide_render = other != name
        catcher.hide_render = name in NO_CATCHER
        sc.render.film_transparent = name not in OPAQUE
        sc.render.image_settings.color_mode = "RGB" if name in OPAQUE else "RGBA"
        # A framed slot or a strip renders one frame at a time, so the camera spans one frame. A slot may give its own
        # scale over the file's.
        poser = posers.get(name)
        shots = list(range(frames)) if poser else frames_of.get(name, [None])
        span = frames if shots == [None] else 1
        scale = slot.get("scale", doc["scale"])
        sc.render.resolution_x = int(round(scale * w * span))
        sc.render.resolution_y = int(round(scale * h))
        ox, oy = ORIGIN[name]
        cam.rotation_euler = (0, 0, 0)
        cam.data.clip_end = 100
        if name in PERSPECTIVE:
            # Over (cx, cy), its frame shifted onto the slot's: a lens whose view spans the frame on the table's plane.
            cx, cy = PERSPECTIVE[name]
            big = max(w, h)
            cam.data.type = "PERSP"
            cam.data.sensor_fit = "AUTO"
            cam.data.lens = cam.data.sensor_width * CAMERA_HEIGHT / big
            cam.data.shift_x = (ox + w / 2 - cx) / big
            cam.data.shift_y = -(oy + h / 2 - cy) / big
            cam.location = W(cx, cy, CAMERA_HEIGHT)
        else:
            cam.data.type = "ORTHO"
            cam.data.shift_x = cam.data.shift_y = 0.0
            cam.location = W(ox + w * span / 2, oy + h / 2, 3000)
            cam.data.ortho_scale = max(w * span, h) * S
        path = os.path.join(out, slot["file"])
        parts = []
        for k, child in enumerate(shots):
            if poser:
                poser(eased((k + 1) / (frames if name in HOLDS_END else frames + 1), *EASE[name]))
            for other in shots if not poser else []:
                if other is not None:
                    other.hide_render = other is not child
            part = path if child is None else os.path.join(out, f".{name}.{k}.png")
            sc.render.filepath = part
            bpy.ops.render.render(write_still=True)
            if not catcher.hide_render:
                clear_haze(part)
            parts.append(part)
        if shots[0] is not None:
            stitch(parts, path)
        print(f"LOGBOOK {name} {int(round(scale * w * frames))}x{sc.render.resolution_y} -> {path}", flush=True)


main()
