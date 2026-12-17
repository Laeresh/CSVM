"""The career's glidebomb (wep_25): our own model, drawn on the pylon and in its fall on every world.

Run headless through scripts/MakeVegetationModel.ps1 -Folder ordnance_models -Species glidebomb.
Writes glidebomb.glb.bin beside this script. GlidebombModel.cs loads it.

The file's nodes, in the gamez frame (metres, Y up, the nose toward -Z, the body's axis on the
origin, which is the pylon's mount point):
- body: the fuselage, its nose band, the dorsal saddle and four tail fins in an X.
- wing_r, wing_l: one wing each, its node origin on the pivot pin atop the saddle. The file holds
  them open, straight out to +X and -X; the engine folds them back along the body by turning each
  about its node's Y (GlidebombModel.FoldDegrees) and unfolds them after release.
Plain colour materials, no texture, one sided, outward winding, flat normals.
"""

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "city_models"))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "model_kit"))
import city_blender as cb  # noqa: E402
import model_kit as K  # noqa: E402
from model_kit import V, poly, put, rot  # noqa: E402

bpy = cb.bpy
Mesh = cb.Mesh

# (name, linear base colour): olive drab, a darker wing grey-green, the yellow nose band.
MATS = [("gb_body", (0.11, 0.12, 0.06)), ("gb_wing", (0.07, 0.08, 0.05)), ("gb_band", (0.55, 0.38, 0.04))]
BODY, WING, BAND = 0, 1, 2
K.configure([None] * len(MATS), 0)

SIDES = 12
# The fuselage's profile (z, radius) from the nose tip to the tail cap; the band rings sit between BAND_Z.
PROFILE = [(-0.95, 0.0), (-0.86, 0.07), (-0.74, 0.125), (-0.58, 0.155), (-0.40, 0.16), (0.30, 0.16),
           (0.55, 0.125), (0.78, 0.07), (0.84, 0.055)]
BAND_Z = (-0.74, -0.58)
SADDLE_TOP = 0.175
PIVOT = (0.0, SADDLE_TOP + 0.025, -0.12)
SPAN, ROOT_CHORD, TIP_CHORD, THICK = 0.78, 0.22, 0.14, 0.022


def ring(z, r):
    return [V((r * math.cos(2 * math.pi * i / SIDES + math.pi / SIDES), r * math.sin(2 * math.pi * i / SIDES + math.pi / SIDES), z))
            for i in range(SIDES)]


def fuselage(m):
    """The lathed body: a cone to the nose tip, quads between rings, a flat tail cap."""
    for (za, ra), (zb, rb) in zip(PROFILE, PROFILE[1:]):
        k = BAND if BAND_Z[0] <= za and zb <= BAND_Z[1] else BODY
        a, b = ring(za, ra), ring(zb, rb)
        for i in range(SIDES):
            j = (i + 1) % SIDES
            mid = (a[i] + a[j] + b[i] + b[j]) / 4
            out = (mid[0], mid[1], 0.0)
            pts = [b[i], b[j], a[j]] if ra == 0 else [a[i], a[j], b[j], b[i]]
            poly(m, pts, k, out)
    zt, rt = PROFILE[-1]
    poly(m, ring(zt, rt), BODY, (0, 0, 1))


def slab(m, outline, thick, k, up):
    """A flat plate of outline [(x, y, z), ...] (planar, convex) thick across, closed."""
    up = V(up) / np.linalg.norm(up)
    lo = [V(p) - up * thick / 2 for p in outline]
    hi = [V(p) + up * thick / 2 for p in outline]
    poly(m, hi, k, up)
    poly(m, lo, k, -up)
    c = sum(V(p) for p in outline) / len(outline)
    for i in range(len(outline)):
        j = (i + 1) % len(outline)
        mid = (V(outline[i]) + V(outline[j])) / 2
        poly(m, [lo[i], lo[j], hi[j], hi[i]], k, mid - c)


def saddle(m):
    """The wing pivot's mount on the spine."""
    x, z0, z1 = 0.06, -0.26, 0.02
    for xa, xb, out in ((-x, -x, (-1, 0, 0)), (x, x, (1, 0, 0))):
        poly(m, [(xa, 0.12, z0), (xa, 0.12, z1), (xb, SADDLE_TOP, z1), (xb, SADDLE_TOP, z0)], BODY, out)
    poly(m, [(-x, SADDLE_TOP, z0), (x, SADDLE_TOP, z0), (x, SADDLE_TOP, z1), (-x, SADDLE_TOP, z1)], BODY, (0, 1, 0))
    poly(m, [(-x, 0.12, z0), (x, 0.12, z0), (x, SADDLE_TOP, z0), (-x, SADDLE_TOP, z0)], BODY, (0, 0, -1))
    poly(m, [(-x, 0.12, z1), (x, 0.12, z1), (x, SADDLE_TOP, z1), (-x, SADDLE_TOP, z1)], BODY, (0, 0, 1))


def fins(m):
    """Four trapezoid fins in an X, so the folded wings ride clear above them."""
    fin = Mesh()
    slab(fin, [(0.0, 0.10, 0.40), (0.0, 0.10, 0.80), (0.0, 0.34, 0.84), (0.0, 0.34, 0.66)], 0.018, BODY, (1, 0, 0))
    for deg in (45, 135, 225, 315):
        put(m, fin, rot(rz=deg))


def wing(side):
    """One wing in its pivot's frame, open: the root on the pin, the tip out along side * X."""
    m = Mesh()
    s = float(side)
    outline = [(0.0, 0.0, -ROOT_CHORD / 2), (s * SPAN, 0.0, -TIP_CHORD / 2 + 0.03),
               (s * SPAN, 0.0, TIP_CHORD / 2 + 0.03), (0.0, 0.0, ROOT_CHORD / 2)]
    # The right wing rides above the left, so the two fold flat one over the other.
    lift = 0.0 if side < 0 else THICK * 1.1
    slab(m, [(x, y + lift, z) for x, y, z in outline], THICK, WING, (0, 1, 0))
    return m


def material(name, rgb):
    mat = cb.grade_material(name, rgb)
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.6
    return mat


def main():
    cb.vb.reset_scene()
    mats = [material(n, c) for n, c in MATS]
    body = Mesh()
    fuselage(body)
    saddle(body)
    fins(body)
    objs = [cb.to_object("body", body, 0, mats)]
    for name, side in (("wing_r", 1), ("wing_l", -1)):
        obj = cb.to_object(name, wing(side), 0, mats)
        # gamez (X, Y, Z) is Blender's (X, -Z, Y), as to_object writes the vertices.
        obj.location = (PIVOT[0], -PIVOT[2], PIVOT[1])
        objs.append(obj)
    out = os.path.join(HERE, "glidebomb.glb")
    for o in bpy.context.scene.objects:
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.gltf(
        filepath=out, export_format="GLB", use_selection=True, export_yup=True, export_apply=True,
        export_normals=True, export_texcoords=True, export_materials="EXPORT",
        export_vertex_color="NONE", export_animations=False, export_extras=False)
    os.replace(out, out + ".bin")
    tris = body.triangles() + 2 * wing(1).triangles()
    print("ORDNANCE glidebomb: %d triangles, %s" % (tris, out + ".bin"))


main()
