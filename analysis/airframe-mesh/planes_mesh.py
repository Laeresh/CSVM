"""Shared reader for the two airframe measurements: the extracted `planes.zbd` node tree and its meshes."""

import json
import os
from math import cos, sin

import numpy as np


class Planes:
    def __init__(self, folder):
        self.nodes, self.models, self.materials, self.textures = (
            json.load(open(os.path.join(folder, name + ".json"), encoding="utf-8"))
            for name in ("nodes", "models", "materials", "textures"))

    def root(self, name):
        return next(i for i, n in enumerate(self.nodes) if n["name"] == name)

    def local(self, index):
        """A node's transform in its parent, as a 4x4 matrix."""
        out = np.eye(4)
        data = self.nodes[index]["data"]
        t = data.get("Object3d", {}).get("transform") if isinstance(data, dict) else None
        if t in ("Initial", None):
            return out
        t = t["RotateTranslateScale"]
        x, y, z = (t["rotate"][a] for a in "xyz")
        out[:3, :3] = rot_z(z) @ rot_y(y) @ rot_x(x) * [t["scale"][a] for a in "xyz"]
        out[:3, 3] = [t["translate"][a] for a in "xyz"]
        return out

    def walk(self, index, skip=(), above=None):
        """Every node under `index` with its transform in the airframe's frame, as (name, index, matrix)."""
        if self.nodes[index]["name"] in skip:
            return
        here = (np.eye(4) if above is None else above) @ self.local(index)
        yield self.nodes[index]["name"], index, here
        for child in self.nodes[index]["child_indices"]:
            yield from self.walk(child, skip, here)

    def polygons(self, index, matrix):
        """The node's polygons as (texture name, corners, triangles), in the frame `matrix` leads to."""
        slot = self.nodes[index]["model_index"]
        if slot < 0 or not self.models[slot]["vertices"]:
            return
        model = self.models[slot]
        points = np.array([[v[a] for a in "xyz"] for v in model["vertices"]])
        points = points @ matrix[:3, :3].T + matrix[:3, 3]
        for p in model["polygons"]:
            ix = p["vertex_indices"]
            if p["flags"]["tri_strip"]:
                tris = [ix[k:k + 3] for k in range(len(ix) - 2)]
            else:
                tris = [[ix[0], ix[k], ix[k + 1]] for k in range(1, len(ix) - 1)]
            yield self.texture(p), points[ix], [points[t] for t in tris]

    def texture(self, polygon):
        material = self.materials[polygon["materials"][0]["material_index"]]
        return self.textures[material["Textured"]["texture_index"]]["name"] if "Textured" in material else ""


def rot_x(a):
    return np.array([[1, 0, 0], [0, cos(a), -sin(a)], [0, sin(a), cos(a)]])


def rot_y(a):
    return np.array([[cos(a), 0, sin(a)], [0, 1, 0], [-sin(a), 0, cos(a)]])


def rot_z(a):
    return np.array([[cos(a), -sin(a), 0], [sin(a), cos(a), 0], [0, 0, 1]])
