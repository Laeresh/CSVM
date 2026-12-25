"""How much of the Firebrand's fixed tail logo its right rudder covers, per rudder angle.

    python analysis/airframe-mesh/logo_occlusion.py <extracted>/planes [degrees ...]

Samples the logo polygon of the fixed right fin (`g600`) on a grid. Turns `r_rudder1` about its hinge
(`rrudder1`), and measures along x how far each sample stands outboard of the rudder's outer skin.
A positive angle is yaw to the right. Without angles it takes 0.5 degrees to the right, and both ways
the visible rudder's full deflection at 50 mph and below, 300 mph, and 387 mph and above
(docs/org/flightModel.md, "Control authority vs speed").
"""

import sys
from math import radians

import numpy as np

from planes_mesh import Planes, rot_y

GRID = 60


def outer_skin(triangles, y, z):
    """The rudder's largest x at one (y, z), or None where the rudder is not behind that point."""
    best = None
    for a, b, c in triangles:
        plane = np.array([[b[1] - a[1], c[1] - a[1]], [b[2] - a[2], c[2] - a[2]]])
        if abs(np.linalg.det(plane)) < 1e-9:
            continue
        u, v = np.linalg.solve(plane, [y - a[1], z - a[2]])
        if u >= -1e-9 and v >= -1e-9 and u + v <= 1 + 1e-9:
            x = a[0] + u * (b[0] - a[0]) + v * (c[0] - a[0])
            best = x if best is None else max(best, x)
    return best


def main(folder, angles):
    planes = Planes(folder)
    tree = {name: (i, m) for name, i, m in planes.walk(planes.root("player_fbrand"), {"cockpit1", "destroyed", "shadow"})
            if name in ("g600", "rrudder1", "r_rudder1")}
    fin, at = tree["g600"]
    logo = [corners for texture, corners, _ in planes.polygons(fin, at) if texture.startswith("fir_taillogo")]
    # The fin carries both halves of the logo. The aft half is the one over the rudder.
    a, b, c, d = max(logo, key=lambda corners: corners[:, 2].mean())
    steps = np.linspace(0, 1, GRID + 1)
    samples = [(1 - u) * (1 - v) * a + u * (1 - v) * b + u * v * c + (1 - u) * v * d for u in steps for v in steps]
    rudder, hinge = tree["r_rudder1"][0], tree["rrudder1"][1]
    print("hinge at", np.round(hinge[:3, 3], 3).tolist())
    for angle in angles:
        turned = hinge.copy()
        turned[:3, :3] = hinge[:3, :3] @ rot_y(radians(angle))
        skin = [t for _, _, tris in planes.polygons(rudder, turned) for t in tris]
        stand = np.array([s[0] - x for s in samples if (x := outer_skin(skin, s[1], s[2])) is not None]) * 1000
        print(f"{angle:6.1f} deg  over the rudder {len(stand) / len(samples):4.0%}  hidden {np.mean(stand < 0):6.1%}"
              f"  deepest {max(0, -stand.min()):4.0f} mm  clearest {max(0, stand.max()):4.0f} mm")


if __name__ == "__main__":
    main(sys.argv[1], [float(a) for a in sys.argv[2:]] or [0.5, 7, 14.2, 35, -7, -14.2, -35])
