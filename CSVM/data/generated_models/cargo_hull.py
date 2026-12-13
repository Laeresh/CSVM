"""The career's cargo airship (#589): a rigid cargo hull of our own, on farms.py's blocks and photo bake.

One file, models/cargo_hull.glb.bin, in the gamez frame: metres, Y up, the bow toward -Z, starboard +X, the
origin at the envelope's middle. The hull is the size and outline class of C2's cargozep2: 666 long, 104 beam,
98 tall. Its nodes, each drawn in the model's frame:

- fins: the four tail fins, painted with the envelope.
- near0: the parts that never change: keel gallery, cargo hold, control car, struts, turret seats.
- envelope0..4: the five canvas sections, bow first, split at z = -194, -64, 64, 194. One gas bag each.
- frame0..4: the rib frame under each section, which is what a burnt section leaves.
- leng1..4 and reng1..4: the nacelles, port and starboard, bow first, each with <name>_prop (the propeller,
  which turns about Z through the empty <name>_hub) and <name>_wreck (the burnt nacelle that replaces both).
- turret0..3 and gun0..3: each turret's traversing cupola and its elevating guns, barrels along -Z, with the
  burnt cupola turret0_wreck a dead one leaves and the
  empties turret0_at (traverse pivot), gun0_at (trunnions) and firepoint0. 0 and 1 are dorsal, 2 and 3 ventral.
- crane_side, crane_trapeze, crane_stern, deck: the four fittings, with the empties hookpoint_side,
  hookpoint_trapeze, hookpoint_stern and deckpoint. A hull shows one crane, and the deck or not.
- fins_flat, fins_steep, fins_long, fins_swept, fins_arc: five more cross tails a hull may wear in place of fins.
- fins_h: the H tail a decked hull wears in place of fins, with its own logo_finh_r and logo_finh_l.
- logo_r, logo_l, logo_fin_r, logo_fin_l: the owner's logo on each flank and each face of the upper fin, their
  UV 0..1 across the square, material logo.
- mid and far: the whole hull as stand-ins; mid_deck the deck's.
- collision0..n: convex hulls of the body. col_<part>: a nacelle's, a turret's or a fitting's own hull.
- debris0..n: loose girders and canvas the falling hull sheds.

Two atlases: cargo_hull (envelope, frame, near0, stand-ins) and cargo_hull_fit (nacelles, turrets, fittings,
debris), each with its _n normal map. The hull is painted at run time: cargo_hull_mask_<layout>.jpg.bin holds,
on the cargo_hull atlas's UV, how much of each texel takes the owner's colour 1 (red), 2 (green) and 3 (blue);
black is bare canvas or structure. LAYOUTS has the four layouts, one per kind of owner.

The envelope, nacelles, fin forms, stand-ins, collision hulls, debris and mask bake are zeppelin_kit.py's, shared
with the class generator zeppelin.py.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species cargo_hull -NoRender.
"""

import json
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import zeppelin_kit as Z  # noqa: E402
from zeppelin_kit import (A, CA, CV, DE, DK, FG, FP, FS, GL, K, PL, ST, TP, UP, V, WH, Mesh, beam, box, bpy, fin, ladder,
                          lattice, poly, put, rail, rot, taper_box, tube)  # noqa: E402

NAME = "cargo_hull"

# ---- the envelope: half-length, half-beam, half-height, stringers, and the five sections' ends

L, RX, RY, SIDES = 333.0, 52.0, 49.0, 36
SECT = [-333.0, -194.0, -64.0, 64.0, 194.0, 333.0]


def prof(z):
    """The envelope's radius at z as a share of its greatest: an elliptic bow, a parallel middle, a tapered stern."""
    t = (z + L) / (2 * L)
    if t < 0.18:
        return math.sqrt(max(0.0, 1 - ((0.18 - t) / 0.18) ** 2))
    if t < 0.55:
        return 1.0
    return 1 - 0.93 * ((t - 0.55) / 0.45) ** 1.8


H = Z.Hull(L, RX, RY, SECT, prof, SIDES)
hull, under, envelope, frame = H.hull, H.under, H.envelope, H.frame


def seeded(name):
    return Z.seeded(NAME, name)


# ---- the fins, at the kit's own size: the cross tails in TAILS, one rolled per hull, and the H tail

# The kit's forms this hull's seed draws from (CargoHull.Fittings); a form added to the kit joins no roll here.
TAILS = ["fins", "fins_flat", "fins_steep", "fins_long", "fins_swept", "fins_arc"]
fin_specs, fins = Z.fin_specs, Z.fins



# ---- the keel gallery, the cargo hold and the control car

GAL = dict(x=13.0, y0=-62.0, y1=-48.0, z0=-210.0, z1=150.0)
HOLD = dict(x=24.0, y0=-83.0, y1=-61.5, z0=-32.0, z1=32.0)     # amidships, under the hull's centre of lift
CAR = dict(x=7.0, y0=-54.0, y1=-45.0, z0=-284.0, z1=-240.0)


def gallery(m):
    x, y0, y1, z0, z1 = GAL["x"], GAL["y0"], GAL["y1"], GAL["z0"], GAL["z1"]
    box(m, -x, x, y0, y1, z0, z1, PL, top=True, bottom=True)
    taper_box(m, x, y0, y1, z0, z0 - 24.0, (0.45, 0.6), PL)
    taper_box(m, x, y0, y1, z1, z1 + 24.0, (0.45, 0.6), PL)
    for s in (-1, 1):
        out = (s, 0, 0)
        # The girder frame: a post each 10 m bay, the two chords, and a diagonal in every other bay.
        for i, z in enumerate(np.arange(z0, z1 + 0.1, 10.0)):
            K.obox(m, (s * x, y0, z), out, -0.35, 0.35, 0, y1 - y0, 0, 0.45, ST)
            if i % 2 == 0 and z + 10 <= z1:
                beam(m, (s * (x + 0.3), y0 + 0.5, z), (s * (x + 0.3), y1 - 4.2, z + 10), ST, 0.3)
        for y in (y0, y1 - 0.6):
            K.obox(m, (s * x, y, (z0 + z1) / 2), out, -(z1 - z0) / 2, (z1 - z0) / 2, 0, 0.6, 0, 0.55, ST)
        # A window in each bay under the top chord, and the cargo doors: a proud leaf on a rail, cross-braced.
        for z in np.arange(z0 + 5.0, z1, 10.0):
            if HOLD["z0"] - 4 < z < HOLD["z1"] + 4:
                continue
            K.face_on(m, (s * x, y1 - 3.6, z), out, -3.9, 3.9, -0.25, 2.45, ST, lift=0.03)
            K.face_on(m, (s * x, y1 - 3.6, z), out, -3.6, 3.6, 0, 2.2, GL, lift=0.05)
            K.face_on(m, (s * x, y1 - 3.6, z), out, -0.1, 0.1, 0, 2.2, ST, lift=0.07)
        for z in np.arange(z0 + 30.0, z1 - 20.0, 40.0):
            if HOLD["z0"] - 12 < z < HOLD["z1"] + 12:
                continue
            c = (s * x, y0 + 0.9, z)
            K.obox(m, c, out, -8.0, 8.0, 0, 8.6, 0.1, 0.4, ST)
            K.face_on(m, c, out, -7.4, 7.4, 0.5, 8.0, DK, lift=0.42)
            K.obox(m, (s * x, y0 + 9.6, z), out, -17.0, 17.0, 0, 0.35, 0, 0.6, ST)
            for a, b in (((-7.4, 0.5), (7.4, 8.0)), ((7.4, 0.5), (-7.4, 8.0))):
                beam(m, (s * (x + 0.5), y0 + 0.9 + a[1], z + a[0] * s), (s * (x + 0.5), y0 + 0.9 + b[1], z + b[0] * s), ST, 0.3)
        # A catwalk under the doors with its rail, and the struts up to the envelope.
        box(m, x if s > 0 else -x - 2.2, x + 2.2 if s > 0 else -x, y0 + 0.2, y0 + 0.4, z0, z1, ST, bottom=True)
        rail(m, (s * (x + 2.1), y0 + 0.4, z0), (s * (x + 2.1), y0 + 0.4, z1), ST, step=5.0, t=0.1)
        for z in np.arange(z0 + 10.0, z1 + 0.1, 20.0):
            beam(m, (s * (x - 1.0), y1, z), (s * 22.0, under(22.0, z) + 0.6, z), ST, 0.7)
            beam(m, (s * 5.0, y1, z), (s * 5.0, under(5.0, z) + 0.6, z), ST, 0.5)
    for z in (-180.0, -60.0, 20.0, 130.0):
        ladder(m, (x + 2.0, y0 + 0.4, z), (x + 2.0, y1, z), ST, (1, 0, 0))


def hold(m):
    x, y0, y1, z0, z1 = HOLD["x"], HOLD["y0"], HOLD["y1"], HOLD["z0"], HOLD["z1"]
    box(m, -x, x, y0, y1, z0, z1, ST, top=True, bottom=True)
    faces = [((s * x, y0, (z0 + z1) / 2), (s, 0, 0), (z1 - z0) / 2) for s in (-1, 1)] + [((0, y0, z), (0, 0, s), x) for z, s in ((z0, -1), (z1, 1))]
    for c, out, half in faces:
        # Ribbed plating between corner posts, a sill and a head rail.
        for u in np.arange(-half + 4.0, half - 1.0, 4.0):
            K.obox(m, c, out, u - 0.2, u + 0.2, 0, y1 - y0, 0, 0.3, ST)
        for u in (-half, half):
            K.obox(m, c, out, u - 0.5, u + 0.5, 0, y1 - y0, 0, 0.6, FS)
        for v in (0.0, y1 - y0 - 0.7):
            K.obox(m, c, out, -half, half, v, v + 0.7, 0, 0.5, FS)
    for s in (-1, 1):
        # A loading door each side with its rail, and the hangers up to the gallery.
        c = (s * x, y0 + 1.5, (z0 + z1) / 2)
        K.obox(m, c, (s, 0, 0), -9.0, 9.0, 0, 14.0, 0.3, 0.7, PL)
        K.obox(m, (s * x, y0 + 16.0, (z0 + z1) / 2), (s, 0, 0), -19.0, 19.0, 0, 0.5, 0.3, 0.9, FS)
        for z in np.arange(z0 + 4.0, z1, 14.0):
            beam(m, (s * x, y1, z), (s * GAL["x"], GAL["y0"] + 4.0, z), ST, 0.6)
    # The bay in the floor, shut: two leaves with their frame.
    cz = (z0 + z1) / 2
    for u0, u1 in ((-9.0, -0.1), (0.1, 9.0)):
        K.obox(m, (0, y0, cz), (0, -1, 0), u0, u1, -8.0, 8.0, 0, 0.25, PL)
    for a in (-1, 1):
        K.obox(m, (0, y0, cz), (0, -1, 0), -9.6, 9.6, a * 8.3 - 0.3, a * 8.3 + 0.3, 0, 0.5, FS)
        K.obox(m, (0, y0, cz), (0, -1, 0), a * 9.3 - 0.3, a * 9.3 + 0.3, -8.6, 8.6, 0, 0.5, FS)


def control_car(m):
    x, y0, y1, z0, z1 = CAR["x"], CAR["y0"], CAR["y1"], CAR["z0"], CAR["z1"]
    box(m, -x, x, y0, y1, z0 + 12.0, z1 - 6.0, PL, top=True, bottom=True)
    taper_box(m, x, y0, y1, z0 + 12.0, z0, (0.5, 0.65), PL)
    taper_box(m, x, y0, y1, z1 - 6.0, z1, (0.6, 0.7), PL)
    for s in (-1, 1):
        for z in np.arange(z0 + 14.0, z1 - 8.0, 4.0):
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -1.8, 1.8, -0.2, 2.6, ST, lift=0.02)
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -1.6, 1.6, 0, 2.4, GL, lift=0.04)
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -0.06, 0.06, 0, 2.4, ST, lift=0.06)
            K.face_on(m, (s * x, y0 + 4.6, z), (s, 0, 0), -1.6, 1.6, 1.5, 1.62, ST, lift=0.06)
        for z in (z0 + 14.0, z1 - 8.0):
            beam(m, (s * (x - 0.5), y1, z), (s * 12.0, under(12.0, z) + 0.5, z), ST, 0.5)
    # The bridge windows wrap the bow's taper.
    for s in (-1, 1):
        a, b = (s * x, y0 + 4.6, z0 + 12.0), (s * x * 0.5, (y0 + y1) / 2 + 0.6, z0)
        a, b = V(a), V(b)
        # The wrapped pane and its frame: a casing behind the glass, four posts and a transom over it, all flat.
        strip = lambda t0, t1, v0, v1, k, off: poly(m, [a + (b - a) * t + V((s * off, (2.4 - 0.8 * t) * v, 0)) for t, v in ((t0, v0), (t1, v0), (t1, v1), (t0, v1))], k, (s, 0, -0.5))
        strip(-0.02, 1.02, -0.08, 1.08, ST, 0.03)
        strip(0.0, 1.0, 0.0, 1.0, GL, 0.05)
        for t in (0.2, 0.4, 0.6, 0.8):
            strip(t - 0.012, t + 0.012, 0.0, 1.0, ST, 0.07)
        strip(0.0, 1.0, 0.62, 0.67, ST, 0.07)
    # The bridge's own windows in the nose: a row ahead and a lower row to look down the approach.
    cy = (y0 + y1) / 2
    K.face_on(m, (0, cy, z0), (0, 0, -1), -3.1, 3.1, -2.5, 2.5, ST, lift=0.02)
    for dx in (-2.0, 0.0, 2.0):
        K.face_on(m, (dx, cy, z0), (0, 0, -1), -0.9, 0.9, 0.2, 2.3, GL, lift=0.04)
        K.face_on(m, (dx, cy, z0), (0, 0, -1), -0.9, 0.9, -2.3, -0.1, GL, lift=0.04)
        K.face_on(m, (dx, cy, z0), (0, 0, -1), -0.05, 0.05, -2.3, 2.3, ST, lift=0.06)
    ladder(m, (0.0, y1, z1 - 3.0), (0.0, under(0.0, z1 - 3.0), z1 - 3.0), ST, (0, 0, 1))
    # The walkway from the car aft to the gallery.
    box(m, -1.0, 1.0, y0 + 0.5, y0 + 0.7, z1, GAL["z0"] - 24.0, ST, bottom=True)
    for s in (-1, 1):
        rail(m, (s * 1.0, y0 + 0.7, z1), (s * 1.0, y0 + 0.7, GAL["z0"] - 24.0), ST, t=0.08)


# ---- the engines: four a side on outriggers, pushers

ENG_Z = [-150.0, -50.0, 60.0, 165.0]
ENG_Y = -26.0
ENG_HALF = Z.ENG_HALF
engine_name = Z.engine_name


def engine_at(side, n):
    """The nacelle's middle: side -1 port (l), 1 starboard (r); n from 0 at the bow."""
    z = ENG_Z[n]
    return V((side * (RX * prof(z) + 14.0), ENG_Y, z))


def nacelle(side, n):
    return Z.nacelle(H, engine_at(side, n), side)


def propeller(side, n):
    return Z.propeller(engine_at(side, n))


def nacelle_wreck(side, n):
    return Z.nacelle_wreck(H, engine_at(side, n), side, seeded("wreck%d%d" % (side, n)))


# ---- the turrets: a seat in near0, a cupola that traverses about the vertical, twin guns that elevate

def turret_seats():
    """(traverse pivot, up or down) of each turret: two on the envelope's back, two under the gallery."""
    return [(V((0.0, RY * prof(-150.0) - 0.4, -150.0)), 1), (V((0.0, RY * prof(150.0) - 0.4, 150.0)), 1),
            (V((0.0, GAL["y0"], -205.0)), -1), (V((0.0, GAL["y0"], 140.0)), -1)]


def turret_rig(i):
    p, up = turret_seats()[i]
    return {"turret%d_at" % i: tuple(p + UP * up * 1.6), "gun%d_at" % i: tuple(p + UP * up * 3.0), "firepoint%d" % i: tuple(p + UP * up * 3.0 + V((0.0, 0.0, -6.5)))}


def turret_seat(m, i):
    p, up = turret_seats()[i]
    y0, y1 = sorted((p[1], p[1] + up * 1.6))
    A.frustum(m, p[0], p[2], 3.6, 3.2, y0, y1, 14, ST, top=ST)
    if up < 0:
        K.cylinder(m, p[0], p[2], 3.6, y0 - 0.01, y0, 14, ST, bottom=ST)


def turret_cupola(i):
    m = Mesh()
    p, up = turret_seats()[i]
    y0, y1 = sorted((p[1] + up * 1.6, p[1] + up * 4.4))
    r0, r1 = (2.7, 1.7) if up > 0 else (1.7, 2.7)
    A.frustum(m, p[0], p[2], r0, r1, y0, y1, 12, FP, top=FP)
    if up < 0:
        K.cylinder(m, p[0], p[2], r0, y0 - 0.01, y0, 12, FP, bottom=FP)
    K.face_on(m, (p[0], p[1] + up * 3.0, p[2] - 2.25), (0, 0, -1), -1.2, 1.2, -0.5, 0.5, DK, lift=0.05)
    return m


def turret_wreck(i):
    """The burnt cupola a dead turret leaves on its seat, its guns gone."""
    return A.charred(turret_cupola(i), seeded("turretwreck%d" % i), 0.8)


def turret_guns(i):
    m = Mesh()
    p, up = turret_seats()[i]
    y = p[1] + up * 3.0
    for dx in (-0.6, 0.6):
        tube(m, p[0] + dx, y, p[2] - 1.5, p[2] - 4.4, 0.22, 0.2, FS, 8)
        tube(m, p[0] + dx, y, p[2] - 4.4, p[2] - 6.5, 0.13, 0.11, CA, 6, cap1=DK)
    box(m, p[0] - 1.0, p[0] + 1.0, y - 0.35, y + 0.35, p[2] - 2.6, p[2] - 1.2, FS, bottom=True)
    return m


# ---- the fittings

HOOK_SIDE = (85.1, -73.0, 46.3)       # cargozep2's own hookpoint
HOOK_TRAPEZE = (0.0, -96.5, 0.0)
HOOK_STERN = (0.0, -28.2, 375.0)
DECK_Y, DECK_Z0, DECK_Z1, DECK_X = 52.0, -90.0, 110.0, 15.0
DECKPOINT = (0.0, DECK_Y + 0.6, 80.0)


def hook_block(m, at, top):
    """The folding arm from top down to its hoop, after the Pandora's: two box segments through an elbow, a
    scissor brace mirroring them, and a closed triangular hoop whose bar is at at."""
    x, y, z = at
    apex = y + 2.4
    drop = top - apex
    e, ym = min(0.3 * drop, 5.0), (top + apex) / 2
    box(m, x - 1.0, x + 1.0, top - 0.3, top, z - 1.6, z + 1.6, FS, bottom=True)
    beam(m, (x, top, z), (x, ym, z + e), FS, 0.9)
    beam(m, (x, ym, z + e), (x, apex, z), FS, 0.7)
    beam(m, (x, top, z), (x, ym, z - e), FG, 0.35)
    beam(m, (x, ym, z - e), (x, apex, z), FG, 0.35)
    beam(m, (x, ym, z - e), (x, ym, z + e), CA, 0.15)
    for a, b in (((0.0, apex), (1.6, y)), ((1.6, y), (-1.6, y)), ((-1.6, y), (0.0, apex))):
        beam(m, (x + a[0], a[1], z), (x + b[0], b[1], z), FS, 0.24)


def crane_side():
    m = Mesh()
    x, y, z = HOOK_SIDE
    gx = GAL["x"]
    # A bracket off the gallery, the mast up into the envelope, the cab, and the lattice jib out to starboard.
    box(m, gx, gx + 8.0, GAL["y0"] - 0.6, GAL["y0"], z - 5.0, z + 5.0, FS, bottom=True)
    for dz in (-4.0, 4.0):
        beam(m, (gx, GAL["y0"] - 6.0, z + dz), (gx + 8.0, GAL["y0"] - 0.6, z + dz), FS, 0.5)
    mx = gx + 4.0
    lattice(m, [(mx - 1.2, GAL["y0"], z - 1.2), (mx + 1.2, GAL["y0"], z - 1.2), (mx + 1.2, GAL["y0"], z + 1.2), (mx - 1.2, GAL["y0"], z + 1.2)],
            [(mx - 1.2, under(mx, z) + 0.5, z - 1.2), (mx + 1.2, under(mx, z) + 0.5, z - 1.2), (mx + 1.2, under(mx, z) + 0.5, z + 1.2), (mx - 1.2, under(mx, z) + 0.5, z + 1.2)], FG, 5, t=0.4)
    box(m, mx - 3.0, mx + 3.0, -56.0, -51.0, z - 3.5, z + 3.5, FP, top=True, bottom=True)
    for s in (-1, 1):
        K.face_on(m, (mx, -53.0, z + s * 3.5), (0, 0, s), -2.2, 2.2, 0, 1.4, GL, lift=0.04)
    K.face_on(m, (mx + 3.0, -53.0, z), (1, 0, 0), -2.6, 2.6, 0, 1.4, GL, lift=0.04)
    jy0, jy1, tip = -57.5, -50.5, x + 1.2
    lattice(m, [(mx + 3.0, jy1, z - 1.6), (mx + 3.0, jy1, z + 1.6), (mx + 3.0, jy0, z + 1.6), (mx + 3.0, jy0, z - 1.6)],
            [(tip, -51.6, z - 0.5), (tip, -51.6, z + 0.5), (tip, -52.8, z + 0.5), (tip, -52.8, z - 0.5)], FG, 14, t=0.45)
    for dz in (-30.0, 30.0):
        zz = z + dz
        beam(m, (40.0, under(40.0, zz) + 0.3, zz), (tip - 1.0, -51.4, z), CA, 0.2)
    beam(m, (mx, under(mx, z) + 0.5, z), (tip - 1.0, -51.4, z), CA, 0.2)
    K.spoked(m, (x, -52.2, z), 1.0, FS, n=12, spokes=4, t=0.14)
    walk = [(mx + 3.0, jy0 + 0.3, z - 0.5), (mx + 3.0, jy0 + 0.3, z + 0.5), (tip - 2.0, -52.6, z + 0.5), (tip - 2.0, -52.6, z - 0.5)]   # the walkway along the jib
    poly(m, walk, FS, (0, 1, 0))
    poly(m, walk, FS, (0, -1, 0))
    rail(m, walk[0], walk[3], FS, step=4.0)
    hook_block(m, HOOK_SIDE, -52.2)
    return m


def crane_trapeze():
    m = Mesh()
    x, y, z = HOOK_TRAPEZE
    fy = HOLD["y0"]
    # The bay open: the dark opening, its frame, the two leaves hanging, and the winch gantry inside.
    K.face_on(m, (0, fy, z), (0, -1, 0), -9.0, 9.0, -8.0, 8.0, DK, lift=0.3)
    for s in (-1, 1):
        leaf = Mesh()
        box(leaf, -0.2, 0.2, -8.9, 0.0, -8.0, 8.0, FP, top=True, bottom=True)
        for dz in np.arange(-6.0, 6.1, 4.0):
            box(leaf, -0.5, 0.5, -8.9, 0.0, dz - 0.15, dz + 0.15, FS, bottom=True)
        put(m, leaf, rot(rz=s * 8.0), (s * 9.4, fy, z))
        beam(m, (s * 9.4, fy - 0.5, z - 7.0), (s * 9.4, fy - 0.5, z + 7.0), FS, 0.4)
    K.wheel(m, (0, fy - 1.0, z), 1.1, 5.0, FG, 12)
    for s in (-1, 1):
        box(m, s * 3.4 - 0.3, s * 3.4 + 0.3, fy - 2.2, fy + 0.1, z - 1.0, z + 1.0, FS, bottom=True)
        # The trapeze: two short A-frames to a bar, short enough that the winch draws a hooked plane into the bay.
        beam(m, (s * 5.0, fy, z - 6.0), (s * 3.6, fy - 9.0, z), FS, 0.5)
        beam(m, (s * 5.0, fy, z + 6.0), (s * 3.6, fy - 9.0, z), FS, 0.5)
        beam(m, (s * 4.3, fy - 4.5, z - 3.0), (s * 4.3, fy - 4.5, z + 3.0), FS, 0.3)
    beam(m, (-4.6, fy - 9.0, z), (4.6, fy - 9.0, z), FS, 0.6)
    lattice(m, [(-4.6, fy - 9.0, z), (-4.3, fy - 4.5, z - 3.0)], [(4.6, fy - 9.0, z), (4.3, fy - 4.5, z - 3.0)], FG, 6, t=0.2, lace=0.2)
    hook_block(m, HOOK_TRAPEZE, fy - 1.0)
    return m


def crane_stern():
    m = Mesh()
    x, y, z = HOOK_STERN
    z0, z1 = 300.0, z + 1.0
    # A three-chord lattice boom out of the tail cone, a planked gangway along its top chord, a platform at its
    # end and a ladder down beside the cable.
    lattice(m, [(0, 6.0, z0), (5.0, -4.0, z0), (-5.0, -4.0, z0)], [(0, 2.4, z1), (0.9, 0.6, z1), (-0.9, 0.6, z1)], FG, 12, t=0.6, lace=0.3)
    gy0, gy1 = 7.0, 2.9
    n = 12
    for i in range(n):
        za, zb = z0 - 6.0 + (z1 - 3.0 - (z0 - 6.0)) * i / n, z0 - 6.0 + (z1 - 3.0 - (z0 - 6.0)) * (i + 1) / n
        ya, yb = gy0 + (gy1 - gy0) * i / n, gy0 + (gy1 - gy0) * (i + 1) / n
        for q, k, o in (([(-1.1, ya, za), (1.1, ya, za), (1.1, yb, zb), (-1.1, yb, zb)], DE, (0, 1, 0)),
                        ([(-1.1, ya - 0.2, za), (1.1, ya - 0.2, za), (1.1, yb - 0.2, zb), (-1.1, yb - 0.2, zb)], FS, (0, -1, 0))):
            poly(m, q, k, o)
        for s in (-1, 1):
            rail(m, (s * 1.1, ya, za), (s * 1.1, yb, zb), FS, step=3.2)
    # The hatch the gangway starts at, where it leaves the cone.
    K.obox(m, (0, gy0, z0 - 6.0), (0, 0, 1), -1.0, 1.0, 0, 2.2, -0.3, 0.3, FS)
    K.face_on(m, (0, gy0, z0 - 6.0), (0, 0, 1), -0.8, 0.8, 0.1, 2.0, DK, lift=0.32)
    box(m, -2.6, 2.6, gy1 - 0.3, gy1 - 0.1, z1 - 3.0, z1 + 3.0, FS, top=False, bottom=True)
    poly(m, [(-2.6, gy1 - 0.1, z1 - 3.0), (2.6, gy1 - 0.1, z1 - 3.0), (2.6, gy1 - 0.1, z1 + 3.0), (-2.6, gy1 - 0.1, z1 + 3.0)], DE, (0, 1, 0))
    rail(m, (-2.6, gy1 - 0.1, z1 + 3.0), (2.6, gy1 - 0.1, z1 + 3.0), FS)
    for s in (-1, 1):
        rail(m, (s * 2.6, gy1 - 0.1, z1 - 3.0), (s * 2.6, gy1 - 0.1, z1 + 3.0), FS)
    K.spoked(m, (0.0, 1.6, z), 0.9, FS, n=12, spokes=4, t=0.14)
    ladder(m, (1.4, y + 1.0, z), (1.4, gy1 - 0.1, z), FS, (0, 0, 1))
    beam(m, (1.4, y + 1.0, z), (0.4, y + 3.6, z), FS, 0.12)
    hook_block(m, HOOK_STERN, 1.6)
    return m


def deck():
    m = Mesh()
    y, z0, z1, hx = DECK_Y, DECK_Z0, DECK_Z1, DECK_X
    poly(m, [(-hx, y, z0), (hx, y, z0), (hx, y, z1), (-hx, y, z1)], DE, (0, 1, 0))
    box(m, -hx, hx, y - 0.5, y, z0, z1, FS, top=False, bottom=True)
    # The round-down aft, the cross-beams and the trusses down to the envelope.
    poly(m, [(-hx, y, z1), (hx, y, z1), (hx, y - 3.4, z1 + 9.0), (-hx, y - 3.4, z1 + 9.0)], DE, (0, 1, 0.4))
    poly(m, [(-hx, y - 0.5, z1), (hx, y - 0.5, z1), (hx, y - 3.9, z1 + 9.0), (-hx, y - 3.9, z1 + 9.0)], FS, (0, -1, -0.4))
    for z in np.arange(z0, z1 + 0.1, 10.0):
        beam(m, (-hx - 3.0, y - 0.9, z), (hx + 3.0, y - 0.9, z), FS, 0.8)
        for s in (-1, 1):
            top = hull(math.pi / 2 - s * 0.42, z)
            beam(m, (s * (hx - 1.0), y - 1.3, z), tuple(top), FS, 0.5)
            beam(m, (s * 4.0, y - 1.3, z), (s * 4.0, RY * prof(z) * 0.995, z), FS, 0.4)
            if z + 10.0 <= z1:
                beam(m, (s * (hx - 1.0), y - 1.3, z), tuple(hull(math.pi / 2 - s * 0.42, z + 10.0)), FG, 0.3)
    # The side catwalks with their rails, the painted lines, the lift, the arrestor wires on their sheave posts.
    for s in (-1, 1):
        box(m, s * hx if s > 0 else -hx - 3.0, hx + 3.0 if s > 0 else -hx, y - 1.5, y - 1.3, z0, z1, FS, bottom=True)
        rail(m, (s * (hx + 3.0), y - 1.3, z0), (s * (hx + 3.0), y - 1.3, z1), FS, step=5.0, t=0.1)
        K.face_on(m, (s * (hx - 0.8), y, (z0 + z1) / 2), (0, 1, 0), -0.25, 0.25, -(z1 - z0) / 2 + 2.0, (z1 - z0) / 2 - 2.0, WH, lift=0.03)
    K.face_on(m, (0, y, (z0 + z1) / 2), (0, 1, 0), -0.4, 0.4, -(z1 - z0) / 2 + 2.0, (z1 - z0) / 2 - 2.0, WH, lift=0.03)
    for z in np.arange(z0 + 20.0, z1 - 10.0, 20.0):
        K.face_on(m, (0, y, z), (0, 1, 0), -3.0, 3.0, -0.2, 0.2, WH, lift=0.03)
    K.face_on(m, (0, y, -55.0), (0, 1, 0), -7.0, 7.0, -8.0, 8.0, FP, lift=0.03)
    for a in (-1, 1):
        K.face_on(m, (0, y, -55.0 + a * 8.0), (0, 1, 0), -7.2, 7.2, -0.15, 0.15, DK, lift=0.05)
        K.face_on(m, (a * 7.1, y, -55.0), (0, 1, 0), -0.15, 0.15, -8.0, 8.0, DK, lift=0.05)
    for z in (50.0, 62.0, 74.0, 86.0):
        beam(m, (-hx + 0.6, y + 0.35, z), (hx - 0.6, y + 0.35, z), CA, 0.12)
        for s in (-1, 1):
            box(m, s * (hx - 0.6) - 0.3, s * (hx - 0.6) + 0.3, y, y + 0.7, z - 0.4, z + 0.4, FS, bottom=False)
    # The island to starboard: a bridge on a base, its windows, a railed top and a mast with a yard.
    ix, iz = hx + 1.0, -30.0
    box(m, ix - 3.0, ix + 3.0, y - 1.3, y + 4.0, iz - 11.0, iz + 11.0, FP, top=True, bottom=True)
    box(m, ix - 2.6, ix + 2.6, y + 4.0, y + 8.0, iz - 8.0, iz + 6.0, FP, top=True)
    for s in (-1, 1):
        K.face_on(m, (ix + s * 2.6, y + 5.6, iz - 1.0), (s, 0, 0), -6.4, 6.4, 0, 1.5, GL, lift=0.04)
    for zz, s in ((iz - 8.0, -1), (iz + 6.0, 1)):
        K.face_on(m, (ix, y + 5.6, zz), (0, 0, s), -2.2, 2.2, 0, 1.5, GL, lift=0.04)
    for a, b in (((ix - 2.6, iz - 8.0), (ix + 2.6, iz - 8.0)), ((ix + 2.6, iz - 8.0), (ix + 2.6, iz + 6.0)), ((ix + 2.6, iz + 6.0), (ix - 2.6, iz + 6.0)), ((ix - 2.6, iz + 6.0), (ix - 2.6, iz - 8.0))):
        rail(m, (a[0], y + 8.0, a[1]), (b[0], y + 8.0, b[1]), FS)
    beam(m, (ix, y + 8.0, iz), (ix, y + 20.0, iz), FS, 0.4)
    beam(m, (ix - 3.5, y + 16.5, iz), (ix + 3.5, y + 16.5, iz), FS, 0.2)
    ladder(m, (ix - 3.1, y, iz + 9.0), (ix - 3.1, y + 4.0, iz + 9.0), FS, (-1, 0, 0))
    # The deck crane forward, to port.
    cx, cz = -hx + 1.5, z0 + 15.0
    A.frustum(m, cx, cz, 1.1, 0.8, y, y + 8.0, 8, FS, top=FS)
    lattice(m, [(cx, y + 8.0, cz - 0.5), (cx, y + 8.0, cz + 0.5), (cx, y + 6.4, cz)], [(cx + 12.0, y + 10.6, cz + 8.0), (cx + 12.0, y + 10.6, cz + 8.6), (cx + 12.0, y + 10.0, cz + 8.3)], FG, 6, t=0.3, lace=0.18)
    beam(m, (cx + 12.0, y + 10.2, cz + 8.3), (cx + 12.0, y + 2.4, cz + 8.3), CA, 0.1)
    return m


# ---- the logo panels: UV 0..1 across the square, v up

def logo_flank(side):
    return Z.logo_flank(H, side)


def logo_fin(side, kind):
    return Z.logo_fin(side, kind)



# ---- stand-ins, collision, debris

def stand_in(sides, rings):
    m = H.stand_in(Mesh(), sides, rings)
    box(m, -GAL["x"], GAL["x"], GAL["y0"], GAL["y1"], GAL["z0"] - 12.0, GAL["z1"] + 12.0, PL, top=False, bottom=True)
    box(m, -HOLD["x"], HOLD["x"], HOLD["y0"], HOLD["y1"], HOLD["z0"], HOLD["z1"], ST, top=False, bottom=True)
    box(m, -CAR["x"], CAR["x"], CAR["y0"], CAR["y1"], CAR["z0"] + 6.0, CAR["z1"] - 3.0, PL, top=False, bottom=True)
    return m


def mid():
    m = stand_in(24, 20)
    for side in (-1, 1):
        for n in range(4):
            Z.nacelle_stand_in(m, H, engine_at(side, n), side)
    return m


def mid_deck():
    m = Mesh()
    box(m, -DECK_X, DECK_X, DECK_Y - 1.4, DECK_Y, DECK_Z0, DECK_Z1, DE, top=True, bottom=True)
    box(m, DECK_X - 2.0, DECK_X + 4.0, DECK_Y, DECK_Y + 8.0, -41.0, -19.0, PL, top=True)
    return m


def collisions():
    """The body's convex hulls: a hull per envelope section, the fins, the gallery, the hold and the car."""
    out = H.section_hulls()
    out.append(K.col_box(-GAL["x"], GAL["x"], GAL["y0"], GAL["y1"], GAL["z0"] - 24.0, GAL["z1"] + 24.0))
    out.append(K.col_box(-HOLD["x"], HOLD["x"], HOLD["y0"], HOLD["y1"], HOLD["z0"], HOLD["z1"]))
    out.append(K.col_box(-CAR["x"], CAR["x"], CAR["y0"], CAR["y1"], CAR["z0"], CAR["z1"]))
    return out


def part_collisions():
    c = {}
    for side in (-1, 1):
        for n in range(4):
            c["col_" + engine_name(side, n)] = Z.nacelle_collision(engine_at(side, n))
    for i, (p, up) in enumerate(turret_seats()):
        y0, y1 = sorted((p[1], p[1] + up * 4.4))
        c["col_turret%d" % i] = K.col_box(p[0] - 3.4, p[0] + 3.4, y0, y1, p[2] - 3.4, p[2] + 3.4)
    c["col_crane_side"] = K.col_box(GAL["x"], HOOK_SIDE[0] + 1.5, -58.0, -50.0, HOOK_SIDE[2] - 2.0, HOOK_SIDE[2] + 2.0)
    c["col_crane_trapeze"] = K.col_box(-9.6, 9.6, HOLD["y0"] - 9.4, HOLD["y0"], HOOK_TRAPEZE[2] - 8.0, HOOK_TRAPEZE[2] + 8.0)
    c["col_crane_stern"] = K.col_box(-3.0, 3.0, -4.0, 8.5, 300.0, 379.0)
    c["col_deck"] = K.col_box(-DECK_X - 3.0, DECK_X + 3.0, DECK_Y - 1.5, DECK_Y, DECK_Z0, DECK_Z1 + 9.0)
    for name in list(TAILS) + ["fins_h"]:
        for i, spec in enumerate(fin_specs(name)):
            c["col_%s%d" % (name, i)] = Mesh()
            fin(c["col_%s%d" % (name, i)], spec, 0, coarse=True)
    c["col_deck_island"] = K.col_box(DECK_X - 2.0, DECK_X + 4.0, DECK_Y, DECK_Y + 8.0, -41.0, -19.0)
    return c


def debris():
    return Z.debris(seeded("debris"), 48.0)


# ---- the paint layouts: how much of a canvas texel takes each of the owner's three colours

def _layout_nation(z, a, th, fin):
    c2 = ((z >= -100) & (z < -34)) | ((z >= 34) & (z < 100))
    c3 = ((z >= -34) & (z < 34)) | (z < -290) | fin
    return np.where(c3, 3, np.where(c2, 2, 1))


def _layout_corporation(z, a, th, fin):
    panel = (z >= -75) & (z < 75) & (a > 12) & (a < 58)
    c2 = ((np.abs(a) < 10) & (z > -300) & (z < 260)) | (a < -55) | fin
    return np.where(panel & ~fin, 3, np.where(c2, 2, 1))


def _layout_security(z, a, th, fin):
    c1 = (z < -238) | (z > 296) | fin
    c2 = ((z >= -238) & (z < -224)) | ((z > 282) & (z <= 296))
    c3 = (z >= -224) & (z < -218)
    return np.where(c1, 1, np.where(c2, 2, np.where(c3, 3, 0)))


def _layout_pirate(z, a, th, fin):
    i = np.floor((th % (2 * math.pi)) / (2 * math.pi / 32))
    j = np.floor((z + 333.0) / 10.8)
    ii = np.where(i < 16, i, 31 - i)
    zig = np.abs(((j + 2 * ii) % 12) - 6)
    band = np.floor((j + zig) / 7)
    slot = np.where(((band * 7 + np.floor(ii / 4)) % 5) != 0, band % 3, (band + 2) % 3)
    return np.where(fin, 3, slot + 1)


LAYOUTS = {"nation": _layout_nation, "corporation": _layout_corporation, "security": _layout_security, "pirate": _layout_pirate}


def prof_np(z):
    t = (z + L) / (2 * L)
    bow = np.sqrt(np.clip(1 - ((0.18 - t) / 0.18) ** 2, 0.0, 1.0))
    stern = 1 - 0.93 * (np.clip(t - 0.55, 0.0, None) / 0.45) ** 1.8
    return np.where(t < 0.18, bow, np.where(t < 0.55, 1.0, stern))


def is_fin(x, y, z):
    """A fin stands clear of the envelope's own radius, aft."""
    return (z > 200.0) & (np.sqrt((x / RX) ** 2 + (y / RY) ** 2) > prof_np(z) * 1.04 + 0.02)


# ---- the file

def build():
    """Every mesh of the file by node name, in two atlas sets, and the marks (empties)."""
    near = Mesh()
    gallery(near)
    hold(near)
    control_car(near)
    for i in range(4):
        turret_seat(near, i)
    hull_set = {"near0": near, "fins_h": fins("fins_h"), "mid": mid(), "far": stand_in(12, 10)}
    hull_set.update({name: fins(name) for name in TAILS})
    for si in range(5):
        hull_set["envelope%d" % si] = envelope(si)
        hull_set["frame%d" % si] = frame(si)
    fit, marks = {}, {}
    for side in (-1, 1):
        for n in range(4):
            name = engine_name(side, n)
            fit[name], fit[name + "_prop"], fit[name + "_wreck"] = nacelle(side, n), propeller(side, n), nacelle_wreck(side, n)
            marks[name + "_hub"] = Z.hub(engine_at(side, n))
    for i in range(4):
        fit["turret%d" % i], fit["gun%d" % i] = turret_cupola(i), turret_guns(i)
        fit["turret%d_wreck" % i] = turret_wreck(i)
        marks.update(turret_rig(i))
    fit.update(crane_side=crane_side(), crane_trapeze=crane_trapeze(), crane_stern=crane_stern(), deck=deck(), mid_deck=mid_deck())
    for i, d in enumerate(debris()):
        fit["debris%d" % i] = d
    marks.update(hookpoint_side=HOOK_SIDE, hookpoint_trapeze=HOOK_TRAPEZE, hookpoint_stern=HOOK_STERN, deckpoint=DECKPOINT)
    logos = {"logo_r": logo_flank(1), "logo_l": logo_flank(-1), "logo_fin_r": logo_fin(1, "cross"), "logo_fin_l": logo_fin(-1, "cross"),
             "logo_finh_r": logo_fin(1, "h"), "logo_finh_l": logo_fin(-1, "h")}
    cols = {"collision%d" % i: c for i, c in enumerate(collisions())}
    cols.update(part_collisions())
    return hull_set, fit, logos, cols, marks


def main():
    args = Z.arg_parser().parse_args(Z.argv())
    B, mats, col_mat, logo_mat = Z.scene(args)

    hull_set, fit, logos, cols, marks = build()
    obj = Z.objects(B, list(hull_set.items()) + list(fit.items()), logos, cols, mats, col_mat, logo_mat)
    everything = list(bpy.context.scene.objects)

    envelopes = [obj["envelope%d" % i] for i in range(5)]
    tails = [obj[n] for n in TAILS if n != "fins"]
    Z.smooth(envelopes + [obj["fins"], obj["fins_h"]] + tails)
    Z.weld(obj["near0"])
    frames = [obj["frame%d" % i] for i in range(5)]
    stand = [obj["mid"], obj["far"]]
    solid = [obj["near0"], obj["fins"]] + envelopes
    # The frame shows only through a burnt section, so it takes a stand-in's share of the atlas and leaves the canvas the rest.
    B.bake(NAME, [solid, [obj["fins_h"]]] + [[t] for t in tails] + [frames, [obj["mid"]], [obj["far"]]], args.hull_size, args.out, everything, Z.look, shrink=stand + frames)
    canvas_faces = {n: [k in (CV, TP) for _, _, k in hull_set[n].faces] for n in hull_set}
    Z.bake_masks(B, solid + [obj["fins_h"]] + tails + stand, canvas_faces, args.out, everything, NAME, LAYOUTS, is_fin)
    live = [obj[n] for n in fit if not n.endswith("_wreck") and not n.startswith("debris") and n != "mid_deck"]
    wrecks = [obj[n] for n in fit if n.endswith("_wreck")]
    loose = [obj[n] for n in fit if n.startswith("debris")]
    B.bake(NAME + "_fit", [live, wrecks, loose, [obj["mid_deck"]]], args.fit_size, args.out, everything, Z.look, shrink=[obj["mid_deck"]])
    Z.bake_plate_mask(B, live, {n: [k == FP for _, _, k in fit[n].faces] for n in fit}, os.path.join(args.out, NAME + "_fit_mask.jpg.bin"), everything)

    path = Z.export(obj, marks, args.out, NAME)
    count = {n: m.triangles() for n, m in list(hull_set.items()) + list(fit.items())}
    group = lambda pre: sum(v for k, v in count.items() if k.startswith(pre))
    engines = sum(v for k, v in count.items() if k[1:4] == "eng" and not k.endswith("_wreck"))
    print("CARGO_HULL %s: near0 %d, fins %d, envelope %d, frame %d, engines %d (wrecks %d), turrets %d, crane_side %d, crane_trapeze %d, "
          "crane_stern %d, deck %d, mid %d, mid_deck %d, far %d, debris %d, collision %d hull(s); %s (%d bytes)" % (
              NAME, count["near0"], count["fins"], group("envelope"), group("frame"), engines,
              sum(v for k, v in count.items() if k.endswith("_wreck")), group("turret") + group("gun"), count["crane_side"],
              count["crane_trapeze"], count["crane_stern"], count["deck"], count["mid"], count["mid_deck"], count["far"], group("debris"),
              len(cols), path, os.path.getsize(path)))
    print("CARGO_HULL marks %s" % json.dumps({k: [round(float(c), 3) for c in v] for k, v in marks.items()}, sort_keys=True))
    if args.render:
        render(obj, os.path.join(args.render, NAME), args.out)


# The review cells' owners: a layout each, in the three colours their paint data resolves to (sRGB).
REVIEW = [("nation", ((179, 35, 54), (255, 255, 255), (60, 59, 110))), ("corporation", ((243, 194, 0), (25, 25, 25), (255, 255, 255))),
          ("security", ((52, 38, 107), (243, 194, 0), (23, 23, 21))), ("pirate", ((177, 130, 66), (119, 74, 43), (66, 39, 15)))]


def render(obj, out, model_dir):
    """Review cells under a sun: the bare hull from four sides, each fitting close, and each layout tinted as the
    game will, the mask's three channels choosing the owner's colours over the canvas."""
    show, aim, shot = Z.review(obj, out)
    body = ["near0", "fins"] + ["envelope%d" % i for i in range(5)] + [n for n in obj if n[1:4] == "eng" and not n.endswith("_wreck")]
    body += ["turret%d" % i for i in range(4)] + ["gun%d" % i for i in range(4)]
    every = body + ["crane_side", "crane_trapeze", "crane_stern"]
    decked = [n for n in every if n != "fins"] + ["fins_h", "deck", "logo_finh_r", "logo_finh_l"]
    show(every)
    for name, d, dist in (("hull__starboard", (1, 0.12, 0), 1100), ("hull__bow_quarter", (0.8, 0.3, -1), 1000), ("hull__stern_below", (0.7, -0.35, 1), 1000), ("hull__above", (0.25, 1, 0.5), 1000)):
        aim((0, -10, 0), d, dist)
        shot(name)
    for name, target, d, dist in (("fit__crane_side", (50, -58, 46), (0.7, -0.15, 1), 150), ("fit__crane_trapeze", (0, -84, 0), (0.6, -0.45, 1), 90),
                                  ("fit__crane_stern", (0, -8, 345), (1, 0.25, 0.6), 130),
                                  ("fit__engine", tuple(engine_at(1, 1)), (1, 0.2, 0.9), 60), ("fit__gallery", (13, -55, -60), (1, -0.1, 0.5), 110),
                                  ("fit__hold", (0, -72, 0), (1, -0.25, -0.8), 130), ("fit__car", (0, -50, -262), (1, -0.1, -0.9), 90)):
        aim(target, d, dist)
        shot(name)
    show(decked)
    for name, target, d, dist in (("fit__deck", (0, 52, 10), (0.6, 0.5, 1), 260), ("hull__h_tail", (0, 10, 150), (0.6, 0.35, 1), 520)):
        aim(target, d, dist)
        shot(name)
    for tail in TAILS:
        show([n for n in every if n != "fins"] + [tail, "logo_fin_r"])
        aim((0, 0, 285), (1, 0.08, 0.25), 300)
        shot("hull__tail_" + tail)
    # A burnt section: the middle one's canvas off, its frame showing.
    show([n for n in every if n != "envelope2"] + ["frame2"])
    aim((0, 0, 0), (1, 0.2, 0.35), 520)
    shot("hull__section_burnt")
    show(every + ["logo_r", "logo_l", "logo_fin_r", "logo_fin_l"])
    logo = obj["logo_r"].data.materials[0]
    logo.use_nodes = True
    next(n for n in logo.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.85, 0.85, 0.82, 1.0)
    for layout, colours in REVIEW:
        untint = Z.tint(obj, "envelope0", os.path.join(model_dir, "%s_mask_%s.jpg.bin" % (NAME, layout)), colours)
        aim((0, -10, 0), (0.85, 0.25, 0.55), 1000)
        shot("paint__" + layout)
        aim((0, 10, 240), (1, 0.2, 0.9), 330)
        shot("paint__%s_stern" % layout)
    untint()



if __name__ == "__main__":
    main()
