"""Generates C2's city models: the suburb facade atlas (city_atlas.SUBURB), its ids texture, and per
resbuild house a model file with a near model and a far box (city_blender.py holds the conventions).

Each HOUSES entry holds measured numbers only (analysis/city-hulls/FINDINGS.md, "C2 house hull
census"): the wall rectangle's half sides, the eave and the top, the ridge's axis and half length
(a ridge as long as its wall is a gable, a shorter one a hip), the roof family its roof texture
belongs to and RGB, the area-weighted mean of every texel. C2 is a daylight chapter whose textures
paint no lit window, so the grade's target is that whole mean, where c5.py takes the unlit texels'.

A wall is built on the atlas's 4 m floor and then scaled to its eave (squash), so a house with a
2.4 m or a 3 m eave shows whole windows, as the original stretches one wall texture over each.
A house under 2 m (resbuild10) keeps the atlas's scale and so shows a windowless wall.
The near model adds what the box leaves out: the roof carried past the walls over a cream fascia,
a chimney, an attic vent on a gable end, a door on a step. The flat-roofed kinds take city_blender's parapets and roof dressing.

  .\\scripts\\MakeVegetationModel.ps1 -Folder city_models -Species c2 -NoRender
"""

import argparse
import os
import sys
import zlib

# No __pycache__ beside the shipped models.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402

import city_blender as cb  # noqa: E402

cb.A.use(cb.A.SUBURB)
RED, CREAM, BUFF, SHOP = 0, 1, 2, 3
# TUNE. The roof's fall past the wall (its reach follows from the pitch), a gable's reach past its end
# wall, the fascia's height, and a chimney's rise over the ridge, in metres.
DROP, RAKE, FASCIA, CHIMNEY_RISE = 0.28, 0.35, 0.2, 0.6


def rect_part(r, t):
    """A wall rectangle and its ridge rectangle as a roof part: outline, tops, skipped edges."""
    return ([(r[0], r[2]), (r[1], r[2]), (r[1], r[3]), (r[0], r[3])],
            [(t[0], t[2]), (t[1], t[2]), (t[1], t[3]), (t[0], t[3])], ())


def roof(parts, y0, y1, drop=0.0, rake=0.0, fascia=0.0, ends=True):
    """The roof over each part (outline [(x, z), ...] at y0, the point each corner rises to at y1, the
    edges left out because another part's roof covers them). An edge whose corners move in carries a
    slope, which falls drop metres past the wall over a fascia; an edge whose corners do not is a
    gable end, a wall triangle on the solid band when ends is set, and the slopes beside it reach
    rake metres past it. Parts may cross: each hides the other's lower part."""
    def build(mesh, planes):
        for outline, tops, skip in parts:
            n = len(outline)
            turn = 1 if sum(outline[i][0] * outline[(i + 1) % n][1] - outline[(i + 1) % n][0] * outline[i][1]
                            for i in range(n)) > 0 else -1
            norm, run, over = [], [], []
            for i in range(n):
                (x0, z0), (x1, z1) = outline[i], outline[(i + 1) % n]
                d = np.array((z1 - z0, x0 - x1), float) * turn
                d /= np.linalg.norm(d)
                norm.append(d)
                run.append(float(np.dot(np.array(tops[i]) - np.array(outline[i]), -d)))
                over.append(0.0 if i in skip else drop * run[i] / (y1 - y0) if run[i] > 1e-6 else rake)
            low = [np.array(outline[i]) + norm[i - 1] * over[i - 1] + norm[i] * over[i] for i in range(n)]
            top = [np.array(tops[i]) + sum(norm[e] * over[e] for e in ((i - 1) % n, i) if run[e] <= 1e-6)
                   for i in range(n)]
            for i in range(n):
                j = (i + 1) % n
                if i in skip:
                    continue
                if run[i] > 1e-6:
                    pts = [(low[i][0], y0 - drop, low[i][1]), (low[j][0], y0 - drop, low[j][1]),
                           (top[j][0], y1, top[j][1]), (top[i][0], y1, top[i][1])]
                    edge = cb._v(pts[1]) - cb._v(pts[0])
                    el = np.linalg.norm(edge)
                    uvs = []
                    for p in pts:
                        q = cb._v(p) - cb._v(pts[0])
                        along = float(np.dot(q, edge / el))
                        uvs.append((along / cb.TW, float(np.linalg.norm(q - edge / el * along)) / cb.TW))
                    out = np.array((norm[i][0], 0.0, norm[i][1]))
                    mesh.face(pts, uvs, cb.ROOF, out + (0, 1, 0))
                    if fascia:
                        band = [pts[0], pts[1], (pts[1][0], pts[1][1] - fascia, pts[1][2]), (pts[0][0], pts[0][1] - fascia, pts[0][2])]
                        mesh.face(band, [(0, 0), (el / cb.TW, 0), (el / cb.TW, fascia / cb.TW), (0, fascia / cb.TW)], cb.METAL, out)
                elif fascia and y1 - y0 >= 1.5:
                    # A near model's gable end carries a dark attic vent under its peak.
                    mx, mz = (outline[i][0] + outline[j][0]) / 2, (outline[i][1] + outline[j][1]) / 2
                    a, b = np.array((mx, mz)) - abs(norm[i][::-1]) * 0.35, np.array((mx, mz)) + abs(norm[i][::-1]) * 0.35 + norm[i] * 0.06
                    vent = cb.Mesh()
                    cb.box(vent, min(a[0], b[0]), max(a[0], b[0]), min(a[1], b[1]), max(a[1], b[1]),
                           y0 + 0.4 * (y1 - y0), y0 + 0.4 * (y1 - y0) + 0.7)
                    add(mesh, vent, family=RED)
                elif ends:
                    pts = [(outline[i][0], y0, outline[i][1]), (outline[j][0], y0, outline[j][1]), (tops[i][0], y1, tops[i][1])]
                    axis = 0 if abs(outline[i][0] - outline[j][0]) < 1e-6 else 2
                    sign = int(round(norm[i][0 if axis == 0 else 1]))
                    v0 = (round(y0 / cb.FLOOR) * cb.FLOOR - cb.SOLID) / cb.TW
                    uvs = [(planes.u(axis, pts[0][axis], sign, cb._v(p)), v0 + (p[1] - y0) / (y1 - y0) * 2 * cb.SOLID / cb.TW)
                           for p in pts]
                    mesh.face(pts, uvs, cb.WALL, np.array((norm[i][0], 0.0, norm[i][1])))
    return build


def squash(mesh, built, eave):
    """Scales everything up to the built eave onto the measured one and shifts the rest with it."""
    for pts, _, _ in mesh.faces:
        for p in pts:
            p[1] = p[1] * eave / built if p[1] <= built + 1e-6 else p[1] - built + eave


def add(mesh, piece, family=None, solid=False):
    """Appends a piece's faces. family puts them on that family's cells (a door on the terracotta roof
    cell); solid maps its wall faces onto the solid patch round a pier at a floor line, so a chimney
    wears the wall's stucco and no window."""
    for pts, uvs, cls in piece.faces:
        if solid and cls == cb.WALL:
            uvs = [((u - round(u)) * 0.1, 0.5 + (v - np.floor(v) - 0.5) * 0.1) for u, v in uvs]
        if family is not None:
            mesh.family[len(mesh.faces)] = family
        mesh.faces.append((pts, uvs, cls))


def chimney(mesh, ridge, eave, top, pick):
    """A stucco chimney a third along the ridge and 0.9 m off it, from inside the roof to over the ridge."""
    (x0, z0), (x1, z1) = ridge
    t = 0.3 if pick % 2 else 0.7
    side = 0.9 if (pick // 2) % 2 else -0.9
    along_x = abs(x1 - x0) >= abs(z1 - z0)
    cx, cz = x0 + (x1 - x0) * t + (0 if along_x else side), z0 + (z1 - z0) * t + (side if along_x else 0)
    w, d = (0.5, 0.35) if along_x else (0.35, 0.5)
    piece = cb.Mesh()
    cb.box(piece, cx - w, cx + w, cz - d, cz + d, eave, top + CHIMNEY_RISE, cls=cb.WALL)
    add(mesh, piece, solid=True)


def door(mesh, planes, r, eave, pick):
    """A dark door on a cream step at a pier of one of the two longer walls, the pier nearest a third along."""
    along_x = r[1] - r[0] >= r[3] - r[2]
    axis, sign = (2, 1 if pick % 2 else -1) if along_x else (0, 1 if pick % 2 else -1)
    coord = (r[3] if sign > 0 else r[2]) if along_x else (r[1] if sign > 0 else r[0])
    k = (axis, round(coord, 2), sign)
    if k not in planes.map:
        return
    _, origin, step, _ = planes.map[k]
    lo, hi = planes.lo[k], planes.hi[k]
    want = lo + (hi - lo) * (0.35 if (pick // 2) % 2 else 0.65)
    marks = [origin + j * step for j in range(-2, 40) if lo + 1.0 < origin + j * step < hi - 1.0]
    if not marks:
        return
    t = min(marks, key=lambda m: abs(m - want))
    h = min(2.05, eave - 0.3)

    def boxed(piece, half, out, y0, y1, cls):
        # t runs along the wall's right direction: sign * x on a z wall, -sign * z on an x wall.
        a, b = sorted((sign * (t - half), sign * (t + half)) if along_x else (-sign * (t - half), -sign * (t + half)))
        c, e = sorted((coord, coord + sign * out))
        cb.box(piece, *((a, b, c, e) if along_x else (c, e, a, b)), y0, y1, cls=cls)

    leaf, stoop = cb.Mesh(), cb.Mesh()
    boxed(leaf, 0.45, 0.08, 0.15, h, cb.ROOF)
    boxed(stoop, 0.8, 0.7, 0.0, 0.15, cb.METAL)
    add(mesh, leaf, family=RED)
    add(mesh, stoop)


def pitched(hx, hz, eave, top, axis, half):
    """A house of one wall rectangle under a ridge along axis of half length half, centred."""
    r = (-hx, hx, -hz, hz)
    t = (-half, half, 0.0, 0.0) if axis == "x" else (0.0, 0.0, -half, half)
    return dict(rects=[r], eave=eave, top=top, tip=t, parts=[rect_part(r, t)], ridge=((t[0], t[2]), (t[1], t[3])))


def flat(rects, eave, near):
    return dict(rects=rects, eave=eave, top=eave, near=near)


# resbuild17, a T: the main block under a gable along x, the wing under a gable along z whose ridge
# runs on to the main ridge, so its slopes make the valleys. The wing's inner edge carries no roof.
MAIN17, WING17 = (-6.36, 6.14, -0.53, 7.47), (-3.86, 4.14, -7.78, -0.53)
T17 = dict(rects=[MAIN17, WING17], eave=4, top=7, ridge=((-6.36, 3.47), (6.14, 3.47)), parts=[
    rect_part(MAIN17, (-6.36, 6.14, 3.47, 3.47)),
    ([(-3.86, -7.78), (4.14, -7.78), (4.14, -0.53), (-3.86, -0.53)],
     [(0.14, -7.78), (0.14, -7.78), (0.14, 3.47), (0.14, 3.47)], (2,))])
# resbuild19, an L under hips whose ridge is an L through (5.3, 0), (0, 0) and (0, 6.7).
L19 = dict(rects=[(-2.75, 6.75, -2.75, 2.75), (-2.75, 2.75, 2.75, 8.25)], eave=3, top=4, ridge=((0.0, 0.0), (5.3, 0.0)), parts=[
    ([(-2.75, -2.75), (6.75, -2.75), (6.75, 2.75), (2.75, 2.75), (2.75, 8.25), (-2.75, 8.25)],
     [(0.0, 0.0), (5.3, 0.0), (5.3, 0.0), (0.0, 0.0), (0.0, 6.7), (0.0, 6.7)], ())])
# The shopfronts, an L of two rectangles (resbuild14 is resbuild13 mirrored in x), and the flat house.
SHOPFRONT = dict(parapet=0.5, kit=[("bulkhead", (0.5, 0.2)), ("vent",), ("vent",), ("vent",)])
FLAT_HOUSE = dict(parapet=0.3, kit=[("chimney", (0.1, 0.5)), ("vent",)])

HOUSES = {
    "resbuild01": dict(pitched(5.34, 9.22, 4, 7, "z", 6.99), roof=RED, rgb=(123, 110, 113)),
    "resbuild02": dict(pitched(4.75, 8.2, 4, 7, "z", 6.21), roof=RED, rgb=(124, 112, 115)),
    "resbuild03": dict(pitched(4.75, 9.5, 4, 7, "z", 7.19), roof=CREAM, rgb=(193, 186, 180)),
    "resbuild04": dict(pitched(4.75, 9.5, 4, 7, "z", 7.19), roof=RED, rgb=(124, 111, 114)),
    "resbuild05": dict(pitched(6.4, 10.87, 4, 5.98, "z", 5.91), roof=BUFF, rgb=(181, 167, 150)),
    "resbuild06": dict(pitched(7.5, 7.54, 4, 6.47, "x", 4.07), roof=CREAM, rgb=(194, 187, 180)),
    "resbuild07": dict(pitched(6.46, 4.5, 3, 5, "x", 6.46), roof=RED, rgb=(126, 115, 118)),
    "resbuild08": dict(pitched(4, 4.5, 3, 5, "z", 4.5), roof=RED, rgb=(131, 121, 124)),
    "resbuild09": dict(pitched(7.26, 5.06, 3, 5, "x", 7.26), roof=BUFF, rgb=(180, 167, 151)),
    "resbuild10": dict(pitched(3.72, 4.03, 1.43, 2.38, "x", 3.72), roof=RED, rgb=(120, 106, 108)),
    "resbuild11": dict(pitched(9.5, 4.5, 4, 7, "x", 9.5), roof=BUFF, rgb=(179, 167, 152)),
    "resbuild12": dict(pitched(5.76, 5.54, 2.39, 3.98, "x", 5.76), roof=CREAM, rgb=(194, 187, 180)),
    "resbuild13": dict(flat([(-6.38, 8.94, 1.27, 14.58), (-3.14, 8.94, -17.44, 1.27)], 4.68, SHOPFRONT),
                       family=SHOP, roof=SHOP, rgb=(124, 119, 99)),
    "resbuild14": dict(flat([(-8.94, 3.14, -17.44, 14.58), (3.14, 6.38, 1.27, 14.58)], 4.68, SHOPFRONT),
                       family=SHOP, roof=SHOP, rgb=(124, 119, 99)),
    "resbuild15": dict(pitched(4.22, 6.43, 2.89, 4.89, "z", 6.43), roof=RED, rgb=(126, 115, 118)),
    "resbuild16": dict(pitched(4.79, 6, 2.39, 3.98, "x", 4.79), roof=BUFF, rgb=(180, 167, 151)),
    "resbuild17": dict(T17, roof=RED, rgb=(125, 115, 117)),
    "resbuild18": dict(pitched(4, 4, 3, 5, "z", 4), roof=CREAM, rgb=(187, 182, 177)),
    "resbuild19": dict(L19, roof=RED, rgb=(124, 117, 119)),
    "resbuild20": dict(pitched(4.09, 5.68, 4, 5.98, "z", 3.09), roof=RED, rgb=(131, 121, 124)),
    "resbuild21": dict(pitched(7.5, 4.5, 4, 6.47, "x", 4.07), roof=BUFF, rgb=(179, 167, 152)),
    "resbuild22": dict(pitched(9.5, 4.5, 4, 7, "x", 9.5), roof=CREAM, rgb=(190, 184, 179)),
    "resbuild23": dict(pitched(5, 4.5, 3, 5, "x", 5), roof=RED, rgb=(129, 119, 121)),
    "resbuild24": dict(pitched(8, 4.5, 3, 5, "x", 8), roof=BUFF, rgb=(180, 167, 151)),
    # The flat stucco house: a terracotta house's walls under the shopfront family's flat roof cell.
    "resbuild25": dict(flat([(-6, 6, -5.5, 5.5)], 4, FLAT_HOUSE), family=RED, roof=SHOP, rgb=(132, 133, 129)),
    "resbuild26": dict(pitched(9.5, 4, 6, 8, "x", 9.5), roof=RED, rgb=(136, 128, 132)),
    "resbuild27": dict(pitched(3.98, 3.58, 2.39, 3.98, "x", 3.98), roof=CREAM, rgb=(189, 183, 178)),
}


def build(model, h):
    """The far box and the near models of one house, on the measured heights."""
    family, eave, top = h.get("family", h["roof"]), h["eave"], h["top"]
    built = eave if eave < 2 else cb.FLOOR * max(1, round(eave / cb.FLOOR))
    crest = built + top - eave
    profile = [(0, h["rects"]), (built, h["rects"])]
    bands = None
    if "tip" in h:
        # One rectangle to its ridge is city_blender's own slope, its gable ends walls.
        profile.append((crest, [h["tip"]]))
    elif "parts" in h:
        profile.append((crest, [(0.0, 0.0, 0.0, 0.0)]))
        bands = {built: roof(h["parts"], built, crest)}
    far = cb.Mesh()
    planes = cb.planes_for(profile, family)
    cb.build_profile(far, planes, profile, gables=True, bands=bands)
    squash(far, built, eave)
    pick = zlib.crc32(model.encode())
    if "parts" in h:
        near = cb.Mesh()
        near.faces = [f for f in far.faces if f[2] != cb.ROOF]
        roof(h["parts"], eave, top, DROP, RAKE, FASCIA, ends=False)(near, planes)
        if eave >= 2:
            chimney(near, h["ridge"], eave, top, pick)
            door(near, planes, h["rects"][0], eave, pick // 4)
    else:
        near = cb.near_model(profile, family, h["near"], np.random.default_rng([pick, 0]))
        squash(near, built, eave)
    for mesh in (far, near):
        for n, face in enumerate(mesh.faces):
            if face[2] == cb.ROOF and n not in mesh.family:
                mesh.family[n] = h["roof"]
    return family, far, [near]


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=os.path.dirname(os.path.abspath(__file__)))
    p.add_argument("--only", nargs="*", help="houses to write (the atlas is always written)")
    # Accepted for the runner's sake, as c5.py does.
    p.add_argument("--render")
    p.add_argument("--data-root")
    p.add_argument("--chapter", default="C2", choices=["C2"])
    return p.parse_args(argv)


def main():
    args = parse_args()
    cb.vb.reset_scene()
    means = cb.write_atlas(args.out, args.chapter)
    for model, h in HOUSES.items():
        if args.only and model not in args.only:
            continue
        family, far, nears = build(model, h)
        factor = cb.grade(far, family, h["rgb"], means, h["roof"])
        mat = cb.grade_material(model, factor)
        objs = [cb.to_object("near%d" % i, m, family, mat) for i, m in enumerate(nears)]
        objs.append(cb.to_object("far", far, family, mat))
        path = cb.export(objs, args.out, args.chapter, model)
        print("CITY %s: %s, far %d triangles; family %d, roof %d; grade %.4f %.4f %.4f; %s (%d bytes)" % (
            model, ", ".join("near%d %d" % (i, m.triangles()) for i, m in enumerate(nears)), far.triangles(),
            family, h["roof"], *factor, path, os.path.getsize(path)))
        for o in objs:
            me = o.data
            cb.bpy.data.objects.remove(o)
            cb.bpy.data.meshes.remove(me)
        cb.bpy.data.materials.remove(mat)


main()
