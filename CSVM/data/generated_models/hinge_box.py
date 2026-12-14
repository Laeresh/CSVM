"""A test fixture, not a game model: the smallest generated model with a moving part.

A 2 m box (`near0`) stands on the origin and a 2 m flap (`flap`) lies on its top, hinged along the top's +Z edge at
(0, 1, 1). The action `open` turns the flap 90 degrees up about the hinge in 2 s. It writes models/hinge_box.glb.bin
through zeppelin_kit's export, which the suite `model-animations` and ModelAnimationFileTests read.

    .\\scripts\\MakeVegetationModel.ps1 -Folder generated_models -Species hinge_box -NoRender
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import zeppelin_kit as Z  # noqa: E402
from zeppelin_kit import Mesh, box, bpy, cb, vb  # noqa: E402

NAME = "hinge_box"
HINGE = (0.0, 1.0, 1.0)


def main():
    args = Z.arg_parser().parse_args(Z.argv())
    vb.reset_scene()
    mat = bpy.data.materials.new("crate")
    body, flap = Mesh(), Mesh()
    box(body, -1.0, 1.0, 0.0, 1.0, -1.0, 1.0, Z.PL, bottom=True)
    box(flap, -1.0, 1.0, 1.0, 1.1, -1.0, 1.0, Z.PL, bottom=True)
    obj = {"near0": cb.to_object("near0", body, 0, mat), "flap": cb.to_object("flap", flap, 0, mat)}
    Z.hinge(obj["flap"], HINGE)
    Z.action(obj["flap"], "open", "rotation", [(0.0, (0.0, 0.0, 0.0)), (2.0, (90.0, 0.0, 0.0))])
    path = Z.export(obj, {}, args.out, NAME)
    print("HINGE_BOX %s %d bytes" % (path, os.path.getsize(path)))


main()
