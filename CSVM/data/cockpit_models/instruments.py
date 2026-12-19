"""The cockpit's own compass and artificial horizon, shown where the Instruments option says New.

Run headless through scripts/MakeVegetationModel.ps1 -Folder cockpit_models -Species instruments.
Writes compass.glb.bin and horizon.glb.bin beside this script. CockpitInstruments.cs mounts them.

Both stand in a cockpit instrument's frame: X right, Y up, the pilot looking along -Z, in the wide
compass size's units and in dial face half-widths.
- compass: `housing` (frame, steel lip, screws, dark box, lubber line), its window centred on the
  origin, and `card`, the drum, whose node origin is its turning axis. Headings rise to the LEFT.
- horizon: `bezel` (ring and bank scale), `wings`, `pointer` (turns with the bank) and `ball`
  (turns with the attitude), whose node origin is its centre.

The housing and the bezel wear a Cycles render of themselves from straight ahead, projected back on
from there. The card and the ball are drawn here, lettering in strokes, so no typeface ships.
"""

import math
import os
import sys
import tempfile

import bmesh
import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
TMP = tempfile.mkdtemp()
CREAM = (0.91, 0.87, 0.74)

# The compass, in the wide size's units. The drum's radius and depth are the original's.
WINDOW_W, WINDOW_H = 3.46, 0.47
OUTER_W, OUTER_H, OUTER_DROP = 3.80, 0.80, -0.025
DRUM_R, DRUM_BACK, DRUM_H = 1.732, 1.85, 0.35
BOX_BACK = 1.24
# The horizon, in bezel radii.
BALL_R, BALL_BACK = 0.91, 1.007


# ---- strokes

def arc(cx, cy, rx, ry, a0, a1, n=14):
    return [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
             cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


SIX = [[(.40, 1), (.20, .68)] + arc(.25, .27, .25, .27, 150, 180, 4), arc(.25, .27, .25, .27, 0, 360, 24)]
# Each glyph's strokes in a cell one tall, and its width.
GLYPHS = {
    "0": ([arc(.25, .74, .25, .26, 0, 180) + arc(.25, .26, .25, .26, 180, 360) + [(.5, .74)]], .5),
    "1": ([[(.06, .78), (.28, 1), (.28, 0)]], .34),
    "2": ([arc(.25, .75, .25, .25, 175, -35) + [(.01, 0), (.5, 0)]], .5),
    "3": ([arc(.25, .76, .24, .24, 150, -90) + arc(.25, .26, .25, .26, 90, -155)], .5),
    "4": ([[(.38, 0), (.38, 1), (0, .26), (.53, .26)]], .53),
    "5": ([[(.46, 1), (.06, 1), (.03, .53)] + arc(.25, .31, .25, .31, 120, -150)], .5),
    "6": (SIX, .5),
    "N": ([[(0, 0), (0, 1), (.5, 0), (.5, 1)]], .5),
    "E": ([[(.44, 1), (0, 1), (0, 0), (.44, 0)], [(0, .51), (.38, .51)]], .44),
    "S": ([arc(.25, .75, .24, .25, 25, 270) + arc(.25, .25, .25, .25, 90, -155)], .5),
    "W": ([[(0, 1), (.18, 0), (.36, .8), (.54, 0), (.72, 1)]], .72),
}


class Sheet:
    """A picture in the surface's own units, origin bottom left."""

    def __init__(self, w_px, h_px, w, h, colour):
        self.px = np.empty((h_px, w_px, 3))
        self.px[:] = colour
        self.sx, self.sy = w_px / w, h_px / h
        self.aa = max(w / w_px, h / h_px)

    def stroke(self, a, b, width, colour):
        pad = width + self.aa
        x0, x1 = int((min(a[0], b[0]) - pad) * self.sx), int((max(a[0], b[0]) + pad) * self.sx) + 1
        y0, y1 = int((min(a[1], b[1]) - pad) * self.sy), int((max(a[1], b[1]) + pad) * self.sy) + 1
        y0, y1 = max(y0, 0), min(y1, self.px.shape[0])
        if y1 <= y0:
            return
        cols = np.arange(x0, x1)
        x = (cols + .5) / self.sx
        y = ((np.arange(y0, y1) + .5) / self.sy)[:, None]
        dx, dy = b[0] - a[0], b[1] - a[1]
        t = np.clip(((x - a[0]) * dx + (y - a[1]) * dy) / max(dx * dx + dy * dy, 1e-12), 0, 1)
        d = np.hypot(x - a[0] - t * dx, y - a[1] - t * dy)
        cover = np.clip((width / 2 - d) / self.aa + .5, 0, 1)[..., None]
        wrapped = cols % self.px.shape[1]
        self.px[y0:y1, wrapped] = self.px[y0:y1, wrapped] * (1 - cover) + np.array(colour) * cover

    def bar(self, x, y0, y1, width, colour):
        """A square-ended upright."""
        half = width / 2
        for k in range(8):
            o = -half + width * (k + .5) / 8
            self.stroke((x + o, y0), (x + o, y1), width / 8 + self.aa * .5, colour)

    def text(self, word, x, y, tall, weight, colour, wide=1.0):
        gap = .2 * tall
        total = sum(GLYPHS[c][1] * tall * wide for c in word) + gap * (len(word) - 1)
        x -= total / 2
        for c in word:
            for line in GLYPHS[c][0]:
                pts = [(x + px * tall * wide, y + py * tall) for px, py in line]
                for a, b in zip(pts, pts[1:]):
                    self.stroke(a, b, weight * tall, colour)
            x += GLYPHS[c][1] * tall * wide + gap

    def image(self, name):
        h, w, _ = self.px.shape
        img = bpy.data.images.new(name, w, h, alpha=False)
        rgba = np.ones((h, w, 4), dtype=np.float32)
        rgba[..., :3] = self.px
        img.pixels.foreach_set(rgba.ravel())
        return saved(img, name)


def saved(img, name):
    img.filepath_raw = os.path.join(TMP, name + ".png")
    img.file_format = "PNG"
    img.save()
    return bpy.data.images.load(img.filepath_raw)


def card_sheet():
    round_ = 2 * math.pi * DRUM_R
    s = Sheet(4096, 256, round_, DRUM_H, (.043, .043, .039))
    names = {0: "N", 45: "NE", 90: "E", 135: "SE", 180: "S", 225: "SW", 270: "W", 315: "NW"}
    for deg in range(0, 360, 5):
        x = round_ * (1 - deg / 360)
        long = deg % 30 == 0 or deg % 45 == 0
        s.bar(x, 0, DRUM_H * (.35 if long else .24 if deg % 10 == 0 else .15), .022 if long else .013, CREAM)
        if deg in names:
            s.text(names[deg], x, .168, .145, .19, CREAM, 1.1)
        elif deg % 30 == 0:
            s.text("%03d" % deg, x, .173, .108, .17, CREAM, 1.1)
    return s.image("card")


def ball_sheet():
    """Equirectangular, in degrees: 360 across, 180 up, the zero meridian in the middle."""
    s = Sheet(2048, 1024, 360, 180, (.32, .225, .15))
    s.px[512:] = (.545, .625, .615)
    dark, light = (.09, .085, .07), (.97, .93, .80)
    s.stroke((0, 90), (360, 90), 1.4, light)
    for up in range(10, 81, 10):
        half = {10: 9, 20: 18, 30: 10.5, 40: 22, 50: 14, 60: 34, 70: 17.5, 80: 17.5}[up]
        for y, ink in ((90 + up, dark), (90 - up, light)):
            s.stroke((180 - half, y), (180 + half, y), 1.15, ink)
            if up in (20, 40, 60):
                for side in (-1, 1):
                    s.text(str(up), 180 + side * (half + 6.5), y - 2.4, 4.8, .17, ink, 1 / math.cos(math.radians(up)))
    return s.image("ball")


# ---- geometry, in Blender's axes: X right, Y away from the pilot, Z up

def paint(name, colour, metal=0.0, rough=.5, noise=0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree
    p = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (*colour, 1)
    p.inputs["Metallic"].default_value = metal
    p.inputs["Roughness"].default_value = rough
    if noise:
        n = t.nodes.new("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value = noise
        n.inputs["Detail"].default_value = 6
        b = t.nodes.new("ShaderNodeBump")
        b.inputs["Strength"].default_value = .35
        b.inputs["Distance"].default_value = .01
        t.links.new(n.outputs[0], b.inputs["Height"])
        t.links.new(b.outputs[0], p.inputs["Normal"])
    return m


def picture(name, img):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree
    p = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    i = t.nodes.new("ShaderNodeTexImage")
    i.image = img
    t.links.new(i.outputs[0], p.inputs["Base Color"])
    return m


def mesh(name, verts, faces, mat, smooth=0):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    me.materials.append(mat)
    if smooth:
        me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
        me.set_sharp_from_angle(angle=math.radians(smooth))
    return o


def outward(o, towards=-1):
    """Winds every face to the pilot's side, or away from the axis where it is edge on."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if sum(f.normal.y * f.calc_area() for f in bm.faces) * towards < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(o.data)
    bm.free()
    return o


def rounded(w, h, r, drop=0.0, seg=6):
    out = []
    for cx, cz, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90),
                       (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        out += [(cx + r * math.cos(math.radians(a0 + 90 * i / seg)),
                 cz + drop + r * math.sin(math.radians(a0 + 90 * i / seg))) for i in range(seg + 1)]
    return out


def loft(name, rings, mat, smooth=28):
    """Rings of (points [(x, z)], y), skinned in order."""
    k = len(rings[0][0])
    verts = [(x, y, z) for pts, y in rings for x, z in pts]
    faces = [(i * k + j, i * k + (j + 1) % k, (i + 1) * k + (j + 1) % k, (i + 1) * k + j)
             for i in range(len(rings) - 1) for j in range(k)]
    return outward(mesh(name, verts, faces, mat, smooth))


def circle(r, seg=64):
    return [(r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg)) for i in range(seg)]


def plate(name, pts, y, mat):
    area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(pts, pts[1:] + pts[:1]))
    pts = pts if area > 0 else pts[::-1]
    return mesh(name, [(x, y, z) for x, z in pts], [tuple(range(len(pts)))], mat)


def slab(name, x0, x1, y0, y1, z0, z1, mat):
    v = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    o = mesh(name, v, f, mat)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data)
    bm.free()
    return o


def join(name, objs):
    with bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs, object=objs[0],
                                   selected_objects=objs):
        bpy.ops.object.join()
    objs[0].name = name
    return objs[0]


def portrait(name, objs, w, h, px_wide, centre_z=0.0, backdrop=(.01, .01, .01)):
    """Renders objs from straight ahead and returns the picture and the projection that lays it back."""
    sc = bpy.context.scene
    for o in sc.collection.objects:
        o.hide_render = o not in objs
    world = bpy.data.worlds.new("w")
    sc.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (.36, .37, .38, 1)
    bg.inputs[1].default_value = .9
    lamp = bpy.data.lights.new("key", "AREA")
    lamp.energy, lamp.size = 420, 4
    lo = bpy.data.objects.new("key", lamp)
    lo.location = (-1.6, -5, 4.5)
    lo.rotation_euler = (math.radians(48), 0, math.radians(-18))
    sc.collection.objects.link(lo)
    cam = bpy.data.cameras.new("cam")
    cam.type = "ORTHO"
    cam.ortho_scale = w
    co = bpy.data.objects.new("cam", cam)
    co.location = (0, -6, centre_z)
    co.rotation_euler = (math.pi / 2, 0, 0)
    sc.collection.objects.link(co)
    sc.camera = co
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 256
    sc.cycles.seed = 1
    sc.cycles.use_denoising = False
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_x, sc.render.resolution_y = px_wide, round(px_wide * h / w)
    sc.render.filepath = os.path.join(TMP, name + "_raw.png")
    bpy.ops.render.render(write_still=True)
    raw = bpy.data.images.load(sc.render.filepath)
    iw, ih = raw.size
    px = np.empty(iw * ih * 4, dtype=np.float32)
    raw.pixels.foreach_get(px)
    px = px.reshape(ih, iw, 4)
    a = px[..., 3:4].copy()
    # Straight colour where the model covers, so a partly covered edge pixel is not darkened twice.
    px[..., :3] = np.where(a > .02, px[..., :3], np.array(backdrop))
    px[..., 3] = 1
    img = bpy.data.images.new(name, iw, ih, alpha=False)
    img.pixels.foreach_set(px.ravel())
    bpy.data.objects.remove(lo)
    bpy.data.objects.remove(co)
    return saved(img, name), lambda x, z: (x / w + .5, (z - centre_z) / h + .5)


def project(o, mat, where):
    """Gives o the one material, its UVs looking from straight ahead."""
    o.data.materials.clear()
    o.data.materials.append(mat)
    for p in o.data.polygons:
        p.material_index = 0
    uv = o.data.uv_layers.new(name="uv")
    for loop, d in zip(o.data.loops, uv.data):
        x, _, z = o.data.vertices[loop.vertex_index].co
        d.uv = where(x, z)


def screw(x, z, y, r, turn):
    steel, slot = bpy.data.materials["steel"], bpy.data.materials["slot"]
    ring = lambda rr: [(x + a, z + b) for a, b in circle(rr, 20)]
    head = loft("screw", [(ring(r), y + .03), (ring(r), y - .012), (ring(r * .8), y - .02)], steel)
    top = plate("top", ring(r * .8), y - .02, steel)
    ca, sa = math.cos(turn), math.sin(turn)
    cut = plate("cut", [(x + a * ca - b * sa, z + a * sa + b * ca) for a, b in
                        ((-.75 * r, -.14 * r), (.75 * r, -.14 * r), (.75 * r, .14 * r), (-.75 * r, .14 * r))],
                y - .0215, slot)
    return [head, top, cut]


def build_compass():
    crackle = paint("crackle", (.022, .022, .022), .1, .5, 60)
    lip = paint("lip", (.62, .62, .60), 1, .42, 25)
    paint("steel", (.8, .8, .78), 1, .3)
    paint("slot", (.004, .004, .004), 0, .8)
    frame = loft("frame", [
        (rounded(OUTER_W, OUTER_H, .12, OUTER_DROP), .08), (rounded(OUTER_W, OUTER_H, .12, OUTER_DROP), -.05),
        (rounded(OUTER_W - .05, OUTER_H - .05, .10, OUTER_DROP), -.085), (rounded(3.60, .58, .05), -.085),
        (rounded(3.52, .52, .04), -.05), (rounded(3.52, .52, .04), .02)], crackle)
    rim = loft("rim", [
        (rounded(3.60, .585, .06), -.08), (rounded(3.585, .57, .06), -.105), (rounded(3.505, .505, .045), -.105),
        (rounded(WINDOW_W, WINDOW_H, .03), -.02), (rounded(WINDOW_W, WINDOW_H, .03), .01)], lip)
    metal = [frame, rim]
    for sx in (-1, 1):
        for sz in (-1, 1):
            metal += screw(sx * 1.842, sz * .315 + OUTER_DROP, -.085, .030, .4 + sx * .5 + sz)
    w, h = 3.84, .84
    img, where = portrait("housing_tex", metal, w, h, 2048, OUTER_DROP)
    skin = picture("housing", img)
    for o in metal:
        project(o, skin, where)
    dark, red = paint("dark", (.004, .004, .004)), paint("lubber", (.7, .03, .015))
    box = loft("box", [(rounded(3.50, .51, .02), .005), (rounded(3.45, .50, .02), BOX_BACK)], dark, 0)
    back = plate("back", rounded(3.45, .50, .02), BOX_BACK, dark)
    line = slab("line", -.009, .009, .024, .036, -WINDOW_H / 2 - .01, WINDOW_H / 2 + .01, red)
    housing = join("housing", metal + [box, back, line])

    seg = 128
    verts, faces = [], []
    for i in range(seg + 1):
        a = 2 * math.pi * i / seg   # degrees of heading, to the left of the front
        verts += [(-DRUM_R * math.sin(a), -DRUM_R * math.cos(a), z) for z in (-DRUM_H / 2, DRUM_H / 2)]
    for i in range(seg):
        faces.append((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2))
    card = mesh("card", verts, faces, picture("card", card_sheet()), 60)
    uv = card.data.uv_layers.new(name="uv")
    for loop, d in zip(card.data.loops, uv.data):
        d.uv = (1 - (loop.vertex_index // 2) / seg, loop.vertex_index % 2)
    card.location = (0, DRUM_BACK, 0)
    return housing, card


def build_horizon():
    black = paint("ring", (.008, .008, .008), 0, .4)
    cream, face = paint("cream", (.78, .74, .5), 0, .6), paint("face", (.004, .004, .004), 0, .8)
    ring = loft("bezel", [(circle(1.0), .04), (circle(1.0), -.05), (circle(.965), -.085), (circle(.90), -.085),
                          (circle(.86), -.04), (circle(.85), .0), (circle(.74), .035), (circle(.76), .5)], black)
    for p in ring.data.polygons:
        if .0 < p.center.y:
            p.material_index = 1
    ring.data.materials.append(face)
    marks = []
    for bank in (-90, -60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60, 90):
        a, long = math.radians(90 - bank), bank % 30 == 0
        r0, r1, half = .765, .85 if long else .815, .011 if long else .008
        ca, sa = math.cos(a), math.sin(a)
        marks.append(plate("mark", [(r * ca - s * half * sa, r * sa + s * half * ca)
                                    for r, s in ((r0, -1), (r1, -1), (r1, 1), (r0, 1))], -.006, cream))
    img, where = portrait("bezel_tex", [ring] + marks, 2.04, 2.04, 1024)
    project(ring, picture("bezel", img), where)
    for m in marks:
        bpy.data.objects.remove(m)

    ink, white = paint("ink", (.004, .004, .004)), paint("white", (.9, .87, .72))
    parts = []
    for s in (-1, 1):
        for y, g, m in ((.012, .034, ink), (.008, .020, white)):
            parts.append(plate("bar", [(s * .55, g), (s * .18, g), (s * .18, -g), (s * .55, -g)], y, m))
            parts.append(plate("arm", [(s * .18, g), (s * .085, -.05 + g * .2), (s * .11, -.085 - g * .6), (s * .20, -g)],
                               y - .0005, m))
    for r, y, m in ((.052, .011, ink), (.036, .007, white)):
        parts.append(plate("dot", circle(r, 24), y, m))
    wings = join("wings", parts)
    pointer = plate("pointer", [(0, .735), (-.06, .635), (.06, .635)], .03, paint("yellow", (.85, .5, .06)))

    across, up = 64, 32
    verts, faces = [], []
    for j in range(up + 1):
        la = -math.pi / 2 + math.pi * j / up
        for i in range(across + 1):
            lo = -math.pi + 2 * math.pi * i / across
            verts.append((BALL_R * math.cos(la) * math.sin(lo), -BALL_R * math.cos(la) * math.cos(lo), BALL_R * math.sin(la)))
    row = across + 1
    for j in range(up):
        for i in range(across):
            a = j * row + i
            faces.append((a, a + 1, a + row + 1, a + row))
    ball = mesh("ball", verts, faces, picture("ball", ball_sheet()), 60)
    uv = ball.data.uv_layers.new(name="uv")
    for loop, d in zip(ball.data.loops, uv.data):
        d.uv = ((loop.vertex_index % row) / across, (loop.vertex_index // row) / up)
    ball.location = (0, BALL_BACK, 0)
    return ring, wings, pointer, ball


def write(name, objs):
    for o in bpy.context.scene.objects:
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    out = os.path.join(HERE, name + ".glb")
    bpy.ops.export_scene.gltf(
        filepath=out, export_format="GLB", use_selection=True, export_yup=True, export_apply=True,
        export_normals=True, export_texcoords=True, export_materials="EXPORT", export_image_format="AUTO",
        export_animations=False, export_extras=False)
    os.replace(out, out + ".bin")
    tris = 0
    for o in objs:
        o.data.calc_loop_triangles()
        tris += len(o.data.loop_triangles)
    print("COCKPIT %s: %d triangles, %d KB" % (name, tris, os.path.getsize(out + ".bin") // 1024))


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


if __name__ == "__main__":
    reset()
    write("compass", build_compass())
    reset()
    write("horizon", build_horizon())
