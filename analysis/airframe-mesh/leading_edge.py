"""How far each damage panel's node origin (`pdp1` to `pdp6`) lies aft of the leading edge of the part it is on.

    python analysis/airframe-mesh/leading_edge.py <extracted>/planes

Cuts the airframe at the origin's own span (x), keeps the cuts within 0.35 m of the origin's height,
and grows one run of touching cuts from the origin forward and aft. The run's front is the leading edge.
Nose is -Z. Prints, per panel: metres aft of the front, the run's length, and the nodes that make it.
"""

import sys

from planes_mesh import Planes

AIRFRAMES = [("Hoplite", "player_autogyro"), ("Hellhound", "player_avenger"), ("Balmoral", "player_balmoral"),
             ("Bloodhawk", "player_bhawk"), ("Brigand", "player_brigand"), ("Devastator", "player_pfighter"),
             ("Firebrand", "player_fbrand"), ("Fury", "player_fury"), ("Kestrel", "player_kestrel"),
             ("Peacemaker", "player_peacemaker"), ("Warhawk", "player_warhawk")]
PANELS = ["pdp%d" % n for n in range(1, 7)]
NOT_THE_SKIN = {"cockpit1", "destroyed", "shadow"}
HEIGHT = 0.35   # how far above or below the origin a cut may lie and still be the same part
TOUCH = 0.02    # the gap across which two cuts still join
NUDGE = 0.0001  # moves the cut off mesh edges that lie exactly in it, which the edge test drops


def cuts(triangles, origin):
    """The z range each triangle covers in the plane x = origin.x, near the origin's height."""
    for name, t in triangles:
        ends = []
        for a, b in ((0, 1), (1, 2), (2, 0)):
            da, db = t[a][0] - origin[0], t[b][0] - origin[0]
            if da * db < 0:
                ends.append(t[a] + da / (da - db) * (t[b] - t[a]))
        if len(ends) == 2 and min(abs(e[1] - origin[1]) for e in ends) < HEIGHT:
            yield min(e[2] for e in ends), max(e[2] for e in ends), name


def run(spans, z):
    front = back = z
    parts = set()
    grew = True
    while grew:
        grew = False
        for lo, hi, name in spans:
            if lo <= back + TOUCH and hi >= front - TOUCH and (lo < front - 1e-6 or hi > back + 1e-6):
                front, back, grew = min(front, lo), max(back, hi), True
                parts.add(name)
    return front, back, sorted(parts)


def main(folder):
    planes = Planes(folder)
    for title, root in AIRFRAMES:
        tree = list(planes.walk(planes.root(root), NOT_THE_SKIN))
        skin = [(name, t) for name, i, m in tree if not name.startswith("pdp")
                for texture, _, tris in planes.polygons(i, m) if texture for t in tris]
        print(title)
        for name, _, m in sorted((n for n in tree if n[0] in PANELS), key=lambda n: n[0]):
            origin = m[:3, 3] + [NUDGE, 0, 0]
            front, back, parts = run(sorted(cuts(skin, origin)), origin[2])
            print(f"  {name}  {origin[2] - front:5.2f} of {back - front:5.2f} m  {', '.join(parts)}")


if __name__ == "__main__":
    main(sys.argv[1])
