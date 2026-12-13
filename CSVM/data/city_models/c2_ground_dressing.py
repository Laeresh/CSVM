"""Generates C2's yard dressing for the Enhanced suburb floor (c2_ground.py): board fences, low
stucco garden walls, clipped hedges, garden sheds, board garages, a parked sedan and a pickup, ash
cans, garden benches, laundry lines and a redwood water tank. The builders' helpers, the file
conventions and the export are c5_ground_dressing.py's, on C2's atlas sheet (city_atlas.SUBURB).

C2 is a daylight chapter, so the surfaces differ from C5's night dressing:
- A kind's roof-class surfaces are graded to its RGB from a suburb roof cell: fences weathered wood
  from the buff tile cell, walls pale stucco from the cream one, hedges, roofs and cars from the flat
  roof's grey green. CityDressing tones C5's board fences and walls dark for the night, so C2's
  fences, walls and pickup carry no board surface.
- The sheet's light metal is cream trim, so it draws garage doors, ash can lids and the washing on
  a line, and no car glass: a car's glass house is its body's dark paint.
- Shed and garage walls are the plank board, untoned on these kinds, brown in daylight.

Each kind stands inside the footprint CityDressing's kind table gives it, long axis along X: a
garage's door and a car's front at +X. The generator reads no game file and does not write the atlas
(c2.py owns C2/facade.png.bin).

  .\\scripts\\MakeVegetationModel.ps1 -Folder city_models -Species c2_ground_dressing -NoRender
"""

import os
import sys

# No __pycache__ beside the shipped models.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import city_blender as cb  # noqa: E402

cb.A.use(cb.A.SUBURB)
import c5_ground_dressing as D  # noqa: E402

TERRACOTTA, CREAM, BUFF, FLAT = 0, 1, 2, 3
TAR, TRIM, PLANK = D.TAR, D.GLASS, D.PLANK
quad, box, frustum = D.quad, D.box, D.frustum


def fence_near(mesh):
    """A board fence 8 m long and 1.5 m tall, its posts and top rail on the -Z side."""
    quad(mesh, [(-4, 0, 0), (4, 0, 0), (4, 1.5, 0), (-4, 1.5, 0)], TAR, (0, 0, 1), both=True)
    for x in (-3.9, 3.9):
        box(mesh, x - 0.06, x + 0.06, -0.12, 0, 0, 1.6, skip=("+z",))
    box(mesh, -3.84, 3.84, -0.07, 0, 1.2, 1.3, skip=("+z", "-x", "+x"))


def fence_far(mesh):
    quad(mesh, [(-4, 0, 0), (4, 0, 0), (4, 1.5, 0), (-4, 1.5, 0)], TAR, (0, 0, 1), both=True)


def wall_near(piers):
    """A stucco garden wall 8 m long and 1.1 m tall under a cap; piers adds three piers."""
    def build(mesh):
        box(mesh, -4, 4, -0.14, 0.14, 0, 1.05, top=None)
        box(mesh, -4, 4, -0.19, 0.19, 1.05, 1.13)
        for x in ((-3.75, 0.0, 3.75) if piers else ()):
            box(mesh, x - 0.25, x + 0.25, -0.24, 0.24, 0, 1.35)
    return build


def wall_far(mesh):
    box(mesh, -4, 4, -0.19, 0.19, 0, 1.13, skip=("-x", "+x"))


GARAGE = (-2.7, 2.7, -1.7, 1.7)


def _door(mesh, x, half, h):
    quad(mesh, [(x, 0, -half), (x, 0, half), (x, h, half), (x, h, -half)], TRIM, (1, 0, 0))


def garage_gable(mesh):
    """A board garage 5.4 x 3.4 m under a gabled roof, the ridge along X at 3.3 m, its cream doors at +X."""
    x0, x1, z0, z1 = GARAGE
    eave, ridge, o = 2.4, 3.3, 0.25
    for z, s in ((z0, -1), (z1, 1)):
        quad(mesh, [(x0, 0, z), (x1, 0, z), (x1, eave, z), (x0, eave, z)], PLANK, (0, 0, s))
    for x, s in ((x0, -1), (x1, 1)):
        quad(mesh, [(x, 0, z0), (x, 0, z1), (x, eave, z1), (x, ridge, 0.0), (x, eave, z0)], PLANK, (s, 0, 0))
    drop = (ridge - eave) / z1 * o
    for z, s in ((z0, -1), (z1, 1)):
        ze = z + s * o
        pts = [(x0 - o, eave - drop, ze), (x1 + o, eave - drop, ze), (x1 + o, ridge, 0.0), (x0 - o, ridge, 0.0)]
        quad(mesh, pts, TAR, (0, z1, s * (ridge - eave)), both=True)
    _door(mesh, x1 + 0.01, 1.2, 2.1)


def garage_flat(mesh):
    """The same footprint under a roof that falls from a false front at the doors to the back."""
    x0, x1, z0, z1 = GARAGE
    lo, hi = 2.3, 2.7
    y = lambda x: lo + (hi - lo) * (x - x0) / (x1 - x0)
    for z, s in ((z0, -1), (z1, 1)):
        quad(mesh, [(x0, 0, z), (x1, 0, z), (x1, hi, z), (x0, lo, z)], PLANK, (0, 0, s))
    quad(mesh, [(x0, 0, z0), (x0, 0, z1), (x0, lo, z1), (x0, lo, z0)], PLANK, (-1, 0, 0))
    quad(mesh, [(x1, 0, z0), (x1, 0, z1), (x1, hi + 0.3, z1), (x1, hi + 0.3, z0)], PLANK, (1, 0, 0), both=True)
    o = 0.2
    roof = [(x0 - o, y(x0 - o) + 0.05, z0 - o), (x1, hi + 0.05, z0 - o), (x1, hi + 0.05, z1 + o), (x0 - o, y(x0 - o) + 0.05, z1 + o)]
    quad(mesh, roof, TAR, (0, 1, 0), both=True)
    _door(mesh, x1 + 0.01, 1.25, 2.1)


def garage_far(mesh):
    x0, x1, z0, z1 = GARAGE
    box(mesh, x0, x1, z0, z1, 0, 2.6, PLANK, TAR)


def sedan_near(mesh):
    """c5_ground_dressing's sedan with its glass house in the body's paint."""
    box(mesh, -2.15, 2.15, -0.86, 0.86, 0.30, 0.62)
    box(mesh, -2.0, 2.05, -0.72, 0.72, 0.62, 1.08)
    frustum(mesh, (-1.8, 0.75, -0.70, 0.70), 1.08, (-1.65, 0.55, -0.64, 0.64), 1.58, TAR)
    box(mesh, -1.72, 0.62, -0.68, 0.68, 1.58, 1.70)
    D.axles(mesh, (-1.35, 1.45), 0.34, 0.80)


def pickup_near(mesh):
    """A pickup, 5.0 x 1.84 x 1.85 m: a chassis with fenders, a hood, a cab and an open bed with low sides."""
    box(mesh, -2.5, 2.5, -0.92, 0.92, 0.35, 0.70)
    box(mesh, 1.5, 2.45, -0.5, 0.5, 0.70, 1.2, skip=("-x",))
    box(mesh, 0.45, 1.5, -0.86, 0.86, 0.70, 1.30, top=None)
    frustum(mesh, (0.5, 1.47, -0.84, 0.84), 1.30, (0.55, 1.32, -0.8, 0.8), 1.85, TAR, TAR)
    for z0, z1 in ((-0.9, -0.82), (0.82, 0.9)):
        box(mesh, -2.5, 0.45, z0, z1, 0.70, 1.2)
    box(mesh, -2.5, -2.42, -0.82, 0.82, 0.70, 1.2, skip=("-z", "+z"))
    D.axles(mesh, (-1.6, 1.75), 0.38, 0.86)


def pickup_far(mesh):
    box(mesh, -2.5, 2.5, -0.92, 0.92, 0.35, 1.2)
    box(mesh, 0.45, 1.5, -0.84, 0.84, 1.2, 1.85)


def laundry_near(sheets):
    """A washing line 7 m long: two T posts, and on its two wires the given sheets, each (x0, x1, the
    lower edge, the wire's side, whether it is the file's coloured cloth rather than white)."""
    def build(mesh):
        for x in (-3.4, 3.4):
            box(mesh, x - 0.05, x + 0.05, -0.05, 0.05, 0, 1.95)
            box(mesh, x - 0.04, x + 0.04, -0.5, 0.5, 1.95, 2.03)
        for x0, x1, low, side, dyed in sheets:
            z = 0.4 * side
            quad(mesh, [(x0, low, z), (x1, low, z), (x1, 1.95, z), (x0, 1.95, z)], TAR if dyed else TRIM, (0, 0, 1), both=True)
    return build


WASH = (((-2.9, -1.0, 0.7, -1, False), (-0.5, 1.5, 0.9, 1, False), (1.9, 2.8, 1.2, -1, True)),
        ((-3.0, -2.1, 1.1, 1, True), (-1.6, 0.3, 0.7, -1, False), (0.9, 2.9, 0.8, 1, False)))


def laundry_far(mesh):
    quad(mesh, [(-2.9, 0.8, 0), (2.8, 0.8, 0), (2.8, 1.95, 0), (-2.9, 1.95, 0)], TRIM, (0, 0, 1), both=True)
    box(mesh, 3.35, 3.45, -0.05, 0.05, 0, 1.95, top=None)


def tank_near(mesh):
    cb.tank(mesh, 0.0, 0.0, 0.0, 1.1)


def tank_far(mesh):
    box(mesh, -0.95, 0.95, -0.95, 0.95, 0, 3.4)


# Per kind as c5_ground_dressing's KINDS. TUNE: the RGB targets are daylight colours, each under its
# family's roof cell so the grade stays at most 1.
KINDS = {
    "gd_fence": dict(family=BUFF, rgb=(90, 74, 58), near=[fence_near], far=fence_far),
    "gd_wall": dict(family=CREAM, rgb=(178, 168, 150), near=[wall_near(False), wall_near(True)], far=wall_far),
    "gd_hedge": dict(family=FLAT, rgb=(44, 62, 38), near=[D.hedge_near(1.2), D.hedge_near(0.95)], far=D.hedge_far),
    "gd_shed": dict(family=FLAT, rgb=(74, 74, 62), near=[D.shed_lean, D.shed_gable], far=D.shed_far),
    "gd_garage": dict(family=FLAT, rgb=(78, 78, 66), near=[garage_gable, garage_flat], far=garage_far),
    "gd_sedan": dict(family=FLAT, rgb=(34, 32, 32), near=[sedan_near], far=D.sedan_far),
    "gd_truck": dict(family=FLAT, rgb=(58, 70, 54), near=[pickup_near], far=pickup_far),
    "gd_ashcans": dict(family=CREAM, rgb=(118, 120, 116), near=[D.ashcans_near], far=D.ashcans_far),
    "gd_bench": dict(family=FLAT, rgb=(40, 52, 40), near=[D.bench_near], far=D.bench_far),
    "gd_laundry": dict(family=CREAM, rgb=(92, 110, 132), near=[laundry_near(WASH[0]), laundry_near(WASH[1])], far=laundry_far),
    "gd_tank": dict(family=BUFF, rgb=(112, 82, 58), near=[tank_near], far=tank_far),
}

if __name__ == "__main__":
    D.main(KINDS, "C2")
