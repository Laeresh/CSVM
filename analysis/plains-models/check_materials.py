"""Checks the farm-town models' wreck material rule (CSVM/data/generated_models/farm_town.py docstring) on
the exported GLBs: every wreck_near0, wreck_far and debris material is one the intact near0 uses or
`char`; for a model with a derelict variant each such material has a `_derelict` twin texture, the
derelict file carries no wreck, and its near0 uses no material that has a twin. A model with a baked
atlas (a .jpg.bin) keeps its wreck on an atlas of its own, so the rule does not cover it.

    python analysis/plains-models/check_materials.py CSVM/data/generated_models/models
"""

import glob
import json
import os
import struct
import sys


def nodes(path):
    b = open(path, "rb").read()
    g = json.loads(b[20:20 + struct.unpack_from("<I", b, 12)[0]])
    out = {}
    for n in g["nodes"]:
        if "mesh" in n:
            out[n["name"]] = {g["materials"][p["material"]]["name"] for p in g["meshes"][n["mesh"]]["primitives"]}
    return out


def twin(name):
    stem, dot, rest = name.partition(".")
    return stem + "_derelict" + dot + rest


def main(folder):
    textures = {os.path.basename(p)[:-len(".png.bin")] for p in glob.glob(os.path.join(folder, "*.png.bin"))}
    bad = 0
    for path in sorted(glob.glob(os.path.join(folder, "*.glb.bin"))):
        name = os.path.basename(path)[:-len(".glb.bin")]
        if name.endswith("_derelict"):
            continue
        n = nodes(path)
        intact = n["near0"]
        if any(os.path.exists(os.path.join(folder, m + ".jpg.bin")) for m in intact):
            continue
        wreck = set().union(*(m for k, m in n.items() if k.startswith(("wreck_near", "wreck_far", "debris"))))
        errs = ["%s not in the intact set" % m for m in sorted(wreck - intact - {"char"})]
        der = os.path.join(folder, name + "_derelict.glb.bin")
        if os.path.exists(der):
            d = nodes(der)
            errs += ["%s has no twin" % m for m in sorted(wreck - {"char"}) if twin(m).partition(".")[0] not in textures]
            errs += ["derelict file carries %s" % k for k in d if k.startswith(("wreck", "debris"))]
            errs += ["derelict near0 keeps %s" % m for m in sorted(d["near0"]) if twin(m).partition(".")[0] in textures]
        bad += bool(errs)
        print("%-18s %s  wreck: %s" % (name, "FAIL " + "; ".join(errs) if errs else "ok", ", ".join(sorted(wreck))))
    print("all ok" if not bad else "%d model(s) fail" % bad)
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
