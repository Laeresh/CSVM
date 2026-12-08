"""The air race ring: a ring hung under a small zeppelin, cleaned out of source/zep_ring.obj.

Run: python CSVM/data/race_gate_models/zep_ring.py
Writes zep_ring.glb.bin beside this script. CourseVisuals.cs loads it. The model is by the
contributor named in source/credits.txt.

The source is a SketchUp export (no .mtl) whose ring hangs in its YZ plane, flown along X. The
cleanup:
- n-gons are ear-clipped, not fanned, so a concave hull face lays no triangle over another;
- a triangle wound against its own vertex normal is turned to agree with it;
- coplanar triangles that cover each other go: a pair from two parts facing each other is a
  hidden joint between touching parts, and both go; any other covered copy loses one;
- degenerate triangles go.

The file's nodes, in the gate's frame scaled so the ring's clear opening is 1 across (the engine
scales by the gate's diameter), the plane flown through being z = 0:
- rim: the flat ring, laid in the XZ plane as Godot's TorusMesh is, so the engine turns it up and
  stripes it by angle the same way;
- hull: the zeppelin, its fins, nacelles and gondola;
- struts: the hangers from the hull to the ring;
- pods: the small nacelle panels;
- props: the four propeller discs.
Every node but the rim is the zeppelin's collider. No materials: the engine paints each node.
"""

import json
import os
import struct
import sys
from collections import defaultdict

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.join(HERE, "source", "zep_ring.obj")
OUT = os.path.join(HERE, "zep_ring.glb.bin")

RIM_GROUPS = {"Mesh43"}
STRUT_GROUPS = {"Mesh1", "Mesh2", "Mesh3", "Mesh4", "Mesh44"}
MATERIAL_PARTS = {"Color_M09": "props", "equal_copy_1": "pods"}
# The rim's clear radius and its band's middle along the flown axis, in source units.
CLEAR_RADIUS = 1.7
RIM_MID_X = 0.0625


def read(path):
    """Positions, normals and the faces as (group, material, [(v, n)...])."""
    pos, nrm, faces = [], [], []
    group = material = None
    for line in open(path):
        p = line.split()
        if not p:
            continue
        if p[0] == "v":
            pos.append([float(x) for x in p[1:4]])
        elif p[0] == "vn":
            nrm.append([float(x) for x in p[1:4]])
        elif p[0] == "g":
            group = p[1]
        elif p[0] == "usemtl":
            material = p[1]
        elif p[0] == "f":
            corners = []
            for t in p[1:]:
                k = t.split("/")
                corners.append((int(k[0]) - 1, int(k[2]) - 1 if len(k) > 2 and k[2] else -1))
            faces.append((group, material, corners))
    return np.array(pos), np.array(nrm), faces


def ear_clip(points):
    """Triangles (index triples into points) of a planar polygon, concave or not."""
    n = np.zeros(3)
    for i in range(len(points)):
        n += np.cross(points[i], points[(i + 1) % len(points)])
    left = list(range(len(points)))
    tris = []
    guard = 0
    while len(left) > 3 and guard < 10000:
        guard += 1
        for k in range(len(left)):
            a, b, c = left[k - 1], left[k], left[(k + 1) % len(left)]
            pa, pb, pc = points[a], points[b], points[c]
            if np.dot(np.cross(pb - pa, pc - pb), n) <= 1e-12:
                continue
            if any(inside(points[o], pa, pb, pc, n) for o in left if o not in (a, b, c)):
                continue
            tris.append((a, b, c))
            del left[k]
            break
        else:
            break  # no ear: a broken polygon, fan what is left
    for k in range(1, len(left) - 1):
        tris.append((left[0], left[k], left[k + 1]))
    return tris


def inside(p, a, b, c, n):
    return all(np.dot(np.cross(q - o, p - o), n) >= -1e-12 for o, q in ((a, b), (b, c), (c, a)))


def part_of(group, material):
    if group in RIM_GROUPS:
        return "rim"
    if group in STRUT_GROUPS:
        return "struts"
    return MATERIAL_PARTS.get(material, "hull")


def triangles(pos, nrm, faces):
    """Every triangle as (part, group, [(v, n)] x 3), wound with its normals."""
    out = []
    for group, material, corners in faces:
        pts = pos[[v for v, _ in corners]]
        for i, j, k in ear_clip(list(pts)):
            tri = [corners[i], corners[j], corners[k]]
            a, b, c = pos[[t[0] for t in tri]]
            face = np.cross(b - a, c - a)
            if np.linalg.norm(face) < 1e-9:
                continue
            if tri[0][1] >= 0 and np.dot(face, nrm[tri[0][1]]) < 0:
                tri = [tri[0], tri[2], tri[1]]
            out.append((part_of(group, material), group, tri))
    return out


def covered(pos, tris):
    """Indices of the triangles the cleanup drops: coplanar copies that cover one another."""
    planes = defaultdict(list)
    normals = []
    for idx, (_, _, tri) in enumerate(tris):
        a, b, c = pos[[t[0] for t in tri]]
        n = np.cross(b - a, c - a)
        n /= np.linalg.norm(n)
        normals.append(n)
        key = n if n[np.argmax(np.abs(n))] > 0 else -n
        planes[(tuple(np.round(key, 2)), round(float(np.dot(key, a)), 2))].append(idx)
    drop = set()
    for (key, _), ids in planes.items():
        axis = int(np.argmax(np.abs(key)))
        keep = [i for i in range(3) if i != axis]
        flat = {i: pos[[t[0] for t in tris[i][2]]][:, keep] for i in ids}
        for x in range(len(ids)):
            for y in range(x + 1, len(ids)):
                i, j = ids[x], ids[y]
                if i in drop or j in drop or not overlaps(flat[i], flat[j]):
                    continue
                facing = np.dot(normals[i], normals[j]) < 0
                if facing and tris[i][1] != tris[j][1]:
                    drop.update((i, j))
                else:
                    drop.add(j)
    return drop


def overlaps(p, q):
    """Whether two flat triangles share area: either's centroid inside the other."""
    def within(pt, t):
        d = [(pt[0] - t[(k + 1) % 3][0]) * (t[k][1] - t[(k + 1) % 3][1])
             - (t[k][0] - t[(k + 1) % 3][0]) * (pt[1] - t[(k + 1) % 3][1]) for k in range(3)]
        return not (min(d) < -1e-9 and max(d) > 1e-9)
    return within(p.mean(0), q) or within(q.mean(0), p)


def to_gate(p):
    """Source units to the gate's frame: flown along -Z, the ring in XY, its clear opening 1 across."""
    x, y, z = (p[..., 0] - RIM_MID_X) / (2 * CLEAR_RADIUS), p[..., 1] / (2 * CLEAR_RADIUS), p[..., 2] / (2 * CLEAR_RADIUS)
    return np.stack([z, y, -x], axis=-1)


def flat_rim(p):
    """A gate-frame point of the rim to its node's frame, in which the ring lies in XZ."""
    return np.stack([p[..., 0], p[..., 2], -p[..., 1]], axis=-1)


def write_glb(parts, path):
    blob = bytearray()
    views, accessors, meshes, nodes = [], [], [], []

    def add(data, target, kind, ctype, minmax):
        while len(blob) % 4:
            blob.append(0)
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(data), "target": target})
        blob.extend(data)
        acc = {"bufferView": len(views) - 1, "componentType": ctype, "count": minmax[2], "type": kind}
        if minmax[0] is not None:
            acc["min"], acc["max"] = minmax[0], minmax[1]
        accessors.append(acc)
        return len(accessors) - 1

    for name, (p, n, idx) in parts.items():
        p32, n32, i32 = p.astype("<f4"), n.astype("<f4"), idx.astype("<u4")
        a_p = add(p32.tobytes(), 34962, "VEC3", 5126, (p32.min(0).tolist(), p32.max(0).tolist(), len(p32)))
        a_n = add(n32.tobytes(), 34962, "VEC3", 5126, (None, None, len(n32)))
        a_i = add(i32.tobytes(), 34963, "SCALAR", 5125, (None, None, len(i32)))
        meshes.append({"name": name, "primitives": [{"attributes": {"POSITION": a_p, "NORMAL": a_n}, "indices": a_i}]})
        nodes.append({"name": name, "mesh": len(meshes) - 1})
    doc = {"asset": {"version": "2.0", "generator": "zep_ring.py"}, "scene": 0,
           "scenes": [{"nodes": list(range(len(nodes)))}], "nodes": nodes, "meshes": meshes,
           "accessors": accessors, "bufferViews": views, "buffers": [{"byteLength": len(blob)}]}
    text = json.dumps(doc, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    while len(blob) % 4:
        blob.append(0)
    body = struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 12 + len(body)) + body)


def main():
    pos, nrm, faces = read(SOURCE)
    tris = triangles(pos, nrm, faces)
    drop = covered(pos, tris)
    kept = [t for i, t in enumerate(tris) if i not in drop]
    parts = {}
    for name in ("rim", "hull", "struts", "pods", "props"):
        mine = [t for t in kept if t[0] == name]
        corners = [c for t in mine for c in t[2]]
        p = to_gate(pos[[v for v, _ in corners]])
        n = np.array([nrm[k] if k >= 0 else [0.0, 0.0, 0.0] for _, k in corners])
        n = to_gate(n + [RIM_MID_X, 0.0, 0.0]) * (2 * CLEAR_RADIUS)  # a direction: undo the shift and scale
        n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
        if name == "rim":
            p, n = flat_rim(p), flat_rim(n)
        parts[name] = (p, n, np.arange(len(p)))
    write_glb(parts, OUT)
    counts = ", ".join(f"{k} {len(v[2]) // 3}" for k, v in parts.items())
    print(f"GATES zep_ring: {len(tris)} triangles, {len(drop)} dropped, kept {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
