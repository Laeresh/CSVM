"""A zeppelin class's model, built from its class file on zeppelin_kit.py's blocks.

Reads CSVM/data/zeppelins/<class>.json and rules.json and writes models/<class>.glb.bin in the gamez frame (metres,
Y up, the bow toward -Z, starboard +X, the origin at the envelope's middle), with the cargo zeppelin's node contract:

- envelope0..n-1 and frame0..n-1: one canvas section and its rib frame per gas bag, bow first, cut evenly along
  the hull. n is the class's gas bags as the rules resolve them.
- leng1..m and reng1..m: the engine pods, port and starboard, bow first, each with <name>_prop, <name>_pod_wreck (the
  torn nacelle), <name>_wreck (its struts), <name>_loose<k> (what flies off as it dies), its hull col_<name> and the empty
  <name>_hub. 2m is the class's engines. All of it, struts, condensers, turret deck and box in mid, is the part kit's (placed).
- turret0..t-1, one per gun turret in the class file's order, each with gun<i> (its barrels), turret<i>_wreck and
  the empties turret<i>_at (traverse pivot), gun<i>_at (trunnions) and firepoint<i>; the flak turrets are the same
  nodes under flak_ (flak_turret0, flak_gun0: a rocket rack). Mounts are placed by the class's turret places
  (mounts()). Their seats are in near0, with each gun pod and the tail turret's gangway; an engine turret's seat is its
  nacelle's own, and an outrigger's gangway a kit part the mounts place into near0.
- crane_<kind> and crane_<kind>_arm, one per entry of the shape's hooks (crane_side, crane_side1, ...): the kit's
  trapeze, side crane or stern crane (zeppelin_kit.crane_<kind>), its fixed base and its arm, with the arm's hull
  col_crane_<kind>_arm and the empty hookpoint_<kind> at the hook. The action crane_<kind> swings the arm from
  deployed, as drawn, to stowed. A trapeze over a gallery stows behind a door in its floor, whose leaves
  crane_trapeze_door_l and crane_trapeze_door_r the same action shuts after the arm. A trapeze at a hangar bay's own station
  rises into that bay instead, and its action shuts the bay's leaves. A side crane reels its hoist
  crane_side_hoist up first and stows in its car behind the wall door crane_side_door_r (_l on port).
- bay_door<i>_l and bay_door<i>_r, one pair per entry of the shape's bay_doors, under the gondola at that station:
  the two leaves, shut as drawn, which the shared action bay_doors opens.
- lbattery1..b and rbattery1..b: each flank's batteries, bow first, an empty at its guns' middle. <gun>_case is a gun's
  plated casemate with its port, which goes with the gas bag it stands on. The
  guns are lbroad1..n and rbroad1..n (n = b times the class's guns a battery, battery 1's first), each with its hull
  col_<gun> and its door <gun>_door. A gun's origin is its muzzle and a door's its hinge; the action
  deploy_<side>battery<i> swings a battery's doors open and runs its guns out (the kit's battery()).
- hangar0..h-1, one per entry of the shape's hangars: the kit's hangar bay, a plated well in the floor of the gondola
  under its station or under the keel, with its hull col_hangar<i>, its burnt casing hangar<i>_wreck, its leaves
  hangar<i>_door_l and hangar<i>_door_r, shut as drawn, and the empty hangar<i>_origin a launch leaves from. The
  action open_hangar<i> swings the leaves down. Over a gallery, or in a car tall enough, the bay sits behind a door in
  its floor: the leaves are the car's own skin on the hull's atlas, and the casing is the dark well behind them.
- fins: the class's one fin form (zeppelin_kit.FORMS). near0: the gondolas, each a plain car of its form (box or
  streamlined) or, with decks, the kit's gallery.
- logo_r, logo_l, logo_fin_r, logo_fin_l: the owner's logo on each flank and each face of the upper fin (the lower fin of
  an inverted Y), material logo.
- mid and far: the whole hull as stand-ins. collision0..n: convex hulls of the body. col_<part>: a
  fin's own hull. debris0..n: what the falling hull sheds.
- wires and col_wire0..n: the kit's strafe wires, a ring at each gas bag seam, or slid along the hull near it, that stands
  clear of the hull's parts (wire_fouls); a class with no clear ring has neither node.

Two atlases, <class> (envelope, fins, frame, near0, stand-ins) and <class>_fit (guns, cranes, bays, wires, debris), each with its _n
normal map, and <class>_fit_mask for its painted plate. <class>_mask_<kind>.jpg.bin holds, on the <class>
atlas's UV, how much of each canvas texel takes the owner's colour 1 (red), 2 (green) and 3 (blue), one mask per
owner kind, and <class>_mask_<kind>_<name>.jpg.bin one for each further paint job a kind lists; the class file's
shape.masks draws them. <class>_lines.jpg.bin holds the canvas's strips, seams and dope (shape.canvas) as a brightness on the
same UV, <class>_n.jpg.bin their relief, and <class>_canvas.jpg.bin which of its texels are canvas. -PaintOnly draws the lines,
the relief, the masks and the wear again off the model file, with no bake.
docs/formats/zeppelin-classes.md has the shape block.

Run headless through scripts/MakeVegetationModel.ps1 -Folder generated_models -Species zeppelin -Class <class>
-NoRender; -Class may also name a class file elsewhere by its path, built into .scratch/zeppelin_scratch/ for a look.
-Fins <form> builds the class with another fin form into .scratch/zeppelin_fins/ for a look, and -Flak builds it with
every turret a flak turret into .scratch/zeppelin_flak/.
"""

import json
import math
import os
import re
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import zeppelin_kit as Z  # noqa: E402
from zeppelin_kit import CV, FP, GL, PL, ST, TP, K, Mesh, V, beam, box, bpy, taper_box  # noqa: E402

CLASSES = os.path.join(os.path.dirname(Z.HERE), "zeppelins")
KINDS = ("nation", "corporation", "security", "pirate")
# Each shape key and what it holds: a number, a list of objects with the keys given, or an object of them.
SHAPE = {"beam": float, "height": float, "bow": float, "stern": float, "stern_power": float, "stern_tip": float, "fins": str,
         "gondolas": ("from", "to", "width", "height"), "engine_rows": ("from", "to", "count", "height"),
         "logo": {"at": float, "half": float, "above": float}, "masks": None, "hooks": ("kind", "at", "flank"), "bay_doors": None,
         "wires": bool, "nose": str, "canvas": str, "engine": str, "seams": bool, "masts": ("at", "on"), "dorsal": list,
         "side": ("at", "height"), "boom": ("at", "height")}
FLANKS = {"starboard": 1, "port": -1}
NOSE_FROM, NOSE_SLOPE = 0.04, 0.36
MASK = {"name": str, "label": str, "colours": dict, "owners": list, "base": int, "fins": int, "fin_edge": int, "gallery": int, "fin_areas": ("colour", "reach", "stations"),
        "areas": ("colour", "blocks", "stations", "above", "below")}
FIN_EDGE = 3.5        # how far in from a fin's leading edge a mask's fin_edge colour reaches, m
# A blocks area's rectangles: their two colours in turn, how many, and each one's length (stations) and height (degrees).
BLOCKS = ("colours", "count", "length", "height")
# Shape keys a class leaves out where it has none of the part: one battery a flank's set, at a station (or one a gun) and
# a height (a share of the half-height above the waist).
SHAPE_OPTIONAL = {"batteries": ("at", "height"), "hangars": ("at",)}
OPTIONAL = {"above", "below"}
OPTIONAL_SHAPE = {"hooks", "bay_doors", "wires", "nose", "seams", "masts", "dorsal", "side", "boom"}
MASTS = {"spine": 1, "keel": -1}
# The bow's form, the shape's nose: the exponent e of (1 - u^2)^e, u the way from the bow's shoulder to its tip. Round is an
# ellipse; pointed is a parabola, whose sides meet at an angle; fair lies between, a small round tip on a lean bow.
NOSES = {"round": 0.5, "fair": 0.75, "pointed": 1.0}
# A turret line's mount: on top of its engine's nacelle or the platform of an outrigger's or the tail's gangway, or a ball
# in an open socket on the nacelle's back, at the gangway's or the boom's end or on the envelope's flank.
MOUNTS = ("top", "ball")
BALL_PLACES = ("engine", "outrigger", "tail", "side", "boom")
OUTRIGGER_BASE = "bracket"          # the base an outrigger's or a boom's ball socket stands in (zeppelin_kit.socket_base)
OUTRIGGER_SOCKET = (2.2, -0.4, 0.0)  # an outrigger ball's socket foot off the platform's middle, outboard, in its rim
# A floor door's leaf names after its stem, in the order of the kit's GALLERY_FLOOR: starboard, then port.
DOOR_LEAVES = ("_door_r", "_door_l")
# A plain car's floor door, over its floor's three points (starboard edge, middle, port edge): a leaf each side, hinged at
# the wall, as the kit's GALLERY_FLOOR hangs a gallery's.
BOX_FLOOR = ((0, 1, 0, 1), (1, 2, 2, -1))
# A plain car's form, its gondola entry's form: each end's length as (share of the car's length, multiple of its height),
# the lesser. The box tapers both ends to a flat face; the streamlined car has a rounded nose and a longer faired tail. The
# freight deck is flat to its ends, and a tiered car's are its lowest deck's (box_ends).
GONDOLA_ENDS = {"box": ((0.18, 2.5), (0.18, 2.5)), "streamlined": ((0.2, 2.2), (0.3, 4.0)), "freight": ((0.0, 0.0), (0.0, 0.0)), "tiered": None}
LOADS = ("tanks", "shed")   # what stands on a freight deck
BOX_NOSE = (0.45, 0.6)   # the box's nose face, a share of the car's width and height


# ---- the class file

def refuse(file, key, why):
    raise SystemExit("%s %s: %s" % (file, key, why))


def number(file, key, v, kind):
    if isinstance(v, bool) or not isinstance(v, (int, float)) or (kind is int and v != int(v)):
        refuse(file, key, "%s expected, got %r" % ("a whole number" if kind is int else "a number", v))
    return kind(v)


def keys(file, key, obj, wanted, optional=()):
    if not isinstance(obj, dict):
        refuse(file, key, "an object expected")
    for k in obj:
        if k not in wanted:
            refuse(file, "%s.%s" % (key, k), "unknown key")
    for k in wanted:
        if k not in obj and k not in optional:
            refuse(file, "%s.%s" % (key, k), "missing")


def pair(file, key, v):
    if not (isinstance(v, list) and len(v) == 2):
        refuse(file, key, "a [from, to] pair expected")
    return [number(file, key, x, float) for x in v]


def gun_stations(battery, guns, length):
    """A battery's gun stations, bow first: its listed ones, or GUN_PITCH apart about its one station."""
    if isinstance(battery["at"], list):
        return sorted(battery["at"])
    return [battery["at"] + Z.GUN_PITCH * (i - (guns - 1) / 2) / length for i in range(guns)]


def check_shape(file, shape, resolved, rules):
    """Refuses a shape block with an unknown or missing key or a malformed value, naming the file and key."""
    keys(file, "shape", shape, {**SHAPE, **SHAPE_OPTIONAL}, OPTIONAL_SHAPE | set(SHAPE_OPTIONAL))
    batteries = shape.get("batteries", [])
    if not isinstance(batteries, list):
        refuse(file, "shape.batteries", "a list expected")
    for i, item in enumerate(batteries):
        at = "shape.batteries[%d]" % i
        keys(file, at, item, SHAPE_OPTIONAL["batteries"])
        number(file, at + ".height", item["height"], float)
        if isinstance(item["at"], list):
            if len(item["at"]) != resolved["battery_guns"]:
                refuse(file, at + ".at", "%d stations, the battery has %d guns" % (len(item["at"]), resolved["battery_guns"]))
            for j, s in enumerate(item["at"]):
                if not 0.0 <= number(file, "%s.at[%d]" % (at, j), s, float) <= 1.0:
                    refuse(file, "%s.at[%d]" % (at, j), "a station from 0 to 1 expected")
        else:
            number(file, at + ".at", item["at"], float)
    if len(batteries) != resolved["batteries"]:
        refuse(file, "shape.batteries", "%d placed, the class has %d a flank" % (len(batteries), resolved["batteries"]))
    # A torpedo's blast reaches every gun under one gas bag, so a flank's guns spread over the bags as evenly as they go.
    if batteries:
        flank = [s for b in batteries for s in gun_stations(b, resolved["battery_guns"], resolved["length"])]
        most = math.ceil(len(flank) / resolved["bags"])
        for bag in range(resolved["bags"]):
            under = sum(1 for s in flank if min(int(s * resolved["bags"]), resolved["bags"] - 1) == bag)
            if under > most:
                refuse(file, "shape.batteries", "%d guns under gas bag %d, a flank's %d guns over %d bags take at most %d to one" % (
                    under, bag, len(flank), resolved["bags"], most))
    hangars = shape.get("hangars", [])
    if not isinstance(hangars, list):
        refuse(file, "shape.hangars", "a list expected")
    for i, item in enumerate(hangars):
        keys(file, "shape.hangars[%d]" % i, item, SHAPE_OPTIONAL["hangars"])
        if not 0.0 <= number(file, "shape.hangars[%d].at" % i, item["at"], float) <= 1.0:
            refuse(file, "shape.hangars[%d].at" % i, "a station from 0 to 1 expected")
    if hangars and not resolved["reserve"]:
        refuse(file, "shape.hangars", "a hangar bay on a class with no aircraft to launch")
    if "dorsal" in shape:
        spine = sum(1 for t in resolved["turrets"] if t["place"] == "dorsal")
        if not isinstance(shape["dorsal"], list) or len(shape["dorsal"]) != spine or not all(0.0 <= number(file, "shape.dorsal", s, float) <= 1.0 for s in shape["dorsal"]):
            refuse(file, "shape.dorsal", "a station from 0 to 1 for each of the %d dorsal turrets expected" % spine)
    for place in [p for p in ("side", "boom") if p in shape]:
        pairs = (sum(1 for t in resolved["turrets"] if t["place"] == place) + 1) // 2
        if not isinstance(shape[place], list) or len(shape[place]) != pairs:
            refuse(file, "shape." + place, "a place for each of the %d pairs of %s turrets expected" % (pairs, place))
        for i, item in enumerate(shape[place]):
            at = "shape.%s[%d]" % (place, i)
            keys(file, at, item, SHAPE[place])
            if not 0.0 <= number(file, at + ".at", item["at"], float) <= 1.0:
                refuse(file, at + ".at", "a station from 0 to 1 expected")
            if not -0.8 <= number(file, at + ".height", item["height"], float) <= 0.8:
                refuse(file, at + ".height", "a share of the half-height from -0.8 to 0.8 expected")
    for k in ("beam", "height", "bow", "stern", "stern_power", "stern_tip"):
        number(file, "shape." + k, shape[k], float)
    if shape.get("nose", "round") not in NOSES:
        refuse(file, "shape.nose", "unknown nose form %r (one of %s)" % (shape["nose"], ", ".join(NOSES)))
    if shape["fins"] not in Z.FORMS:
        refuse(file, "shape.fins", "unknown fin form %r (one of %s)" % (shape["fins"], ", ".join(Z.FORMS)))
    for k in ("gondolas", "engine_rows"):
        if not isinstance(shape[k], list):
            refuse(file, "shape." + k, "a list expected")
        for i, item in enumerate(shape[k]):
            at = "shape.%s[%d]" % (k, i)
            keys(file, at, item, SHAPE[k] + (("decks", "form", "loads") if k == "gondolas" else ("size",)), {"decks", "form", "loads", "size"})
            if item.get("size", "large") not in Z.ENGINE_SIZES:
                refuse(file, at + ".size", "unknown engine size %r (one of %s)" % (item["size"], ", ".join(Z.ENGINE_SIZES)))
            for f in SHAPE[k]:
                number(file, "%s.%s" % (at, f), item[f], int if f == "count" else float)
            if "form" in item and (item["form"] not in GONDOLA_ENDS or "decks" in item):
                refuse(file, at + ".form", "a plain car's form (one of %s) expected; a gallery has its own" % ", ".join(GONDOLA_ENDS))
            if "loads" in item and (item.get("form") != "freight" or not isinstance(item["loads"], list)):
                refuse(file, at + ".loads", "a list of loads on a freight deck expected")
            for j, load in enumerate(item.get("loads", [])):
                keys(file, "%s.loads[%d]" % (at, j), load, ("kind", "from", "to"))
                if load["kind"] not in LOADS:
                    refuse(file, "%s.loads[%d].kind" % (at, j), "unknown load %r (one of %s)" % (load["kind"], ", ".join(LOADS)))
                a, b = (number(file, "%s.loads[%d].%s" % (at, j, f), load[f], float) for f in ("from", "to"))
                if not item["from"] <= a < b <= item["to"]:
                    refuse(file, "%s.loads[%d]" % (at, j), "a stretch inside the deck's %g to %g expected" % (item["from"], item["to"]))
            decks = item.get("decks", [])
            if not isinstance(decks, list) or ("decks" in item and not decks):
                refuse(file, at + ".decks", "a list of [from, to] stretches expected")
            for j, deck in enumerate(decks):
                a, b = pair(file, "%s.decks[%d]" % (at, j), deck)
                if not item["from"] <= a < b <= item["to"]:
                    refuse(file, "%s.decks[%d]" % (at, j), "a stretch inside the gallery's %g to %g expected" % (item["from"], item["to"]))
    keys(file, "shape.logo", shape["logo"], SHAPE["logo"])
    for f in SHAPE["logo"]:
        number(file, "shape.logo." + f, shape["logo"][f], float)
    keys(file, "shape.masks", shape["masks"], KINDS)
    colour = lambda at, v: number(file, at, v, int) in (0, 1, 2, 3) or refuse(file, at, "a colour 0 to 3 expected")
    for kind in KINDS:
        listed = shape["masks"][kind]
        if isinstance(listed, list) and (not listed or len({m.get("name") for m in listed if isinstance(m, dict)}) != len(listed)):
            refuse(file, "shape.masks." + kind, "a mask or a list of masks with names of their own expected")
        for j, spec in enumerate(listed if isinstance(listed, list) else [listed]):
            at = "shape.masks.%s%s" % (kind, "[%d]" % j if isinstance(listed, list) else "")
            keys(file, at, spec, MASK, {"fin_edge", "fin_areas", "gallery", "owners", "label", "colours"} | ({"name"} if isinstance(spec, dict) and not isinstance(listed, list) else set()))
            if "name" in spec and not (isinstance(spec["name"], str) and spec["name"].isascii() and spec["name"].isalnum() and spec["name"].islower()):
                refuse(file, at + ".name", "one lower case word expected")
            if not (isinstance(spec.get("owners", []), list) and all(isinstance(o, str) for o in spec.get("owners", []))):
                refuse(file, at + ".owners", "a list of faction ids expected")
            for f in [f for f in ("base", "fins", "fin_edge", "gallery") if f in spec]:
                colour("%s.%s" % (at, f), spec[f])
            for i, area in enumerate(spec.get("fin_areas", [])):
                a = "%s.fin_areas[%d]" % (at, i)
                keys(file, a, area, MASK["fin_areas"], {"reach", "stations"})
                colour(a + ".colour", area["colour"])
                for f in ("reach", "stations"):
                    if f in area:
                        pair(file, "%s.%s" % (a, f), area[f])
            for i, area in enumerate(spec["areas"]):
                a = "%s.areas[%d]" % (at, i)
                keys(file, a, area, MASK["areas"], OPTIONAL | {"colour", "blocks"})
                if ("colour" in area) == ("blocks" in area):
                    refuse(file, a, "a colour or blocks expected, not both")
                if "colour" in area:
                    colour(a + ".colour", area["colour"])
                else:
                    b = area["blocks"]
                    keys(file, a + ".blocks", b, BLOCKS)
                    if not (isinstance(b["colours"], list) and len(b["colours"]) == 2):
                        refuse(file, a + ".blocks.colours", "two colours expected")
                    for c in b["colours"]:
                        colour(a + ".blocks.colours", c)
                    number(file, a + ".blocks.count", b["count"], int)
                    for f in ("length", "height"):
                        pair(file, "%s.blocks.%s" % (a, f), b[f])
                for f in ("stations", "above", "below"):
                    if f in area:
                        pair(file, "%s.%s" % (a, f), area[f])
    for i, hook in enumerate(shape.get("hooks", [])):
        at = "shape.hooks[%d]" % i
        keys(file, at, hook, SHAPE["hooks"], {"flank"})
        if hook["kind"] not in rules["hooks"]:
            refuse(file, at + ".kind", "unknown hook kind %r (one of %s)" % (hook["kind"], ", ".join(rules["hooks"])))
        number(file, at + ".at", hook["at"], float)
        if ("flank" in hook) != (hook["kind"] == "side") or hook.get("flank", "starboard") not in FLANKS:
            refuse(file, at + ".flank", "a side crane names its flank (starboard or port), no other hook does")
    for i, mast in enumerate(shape.get("masts", [])):
        at = "shape.masts[%d]" % i
        keys(file, at, mast, SHAPE["masts"])
        number(file, at + ".at", mast["at"], float)
        if mast["on"] not in MASTS:
            refuse(file, at + ".on", "spine or keel expected")
    for i, door in enumerate(shape.get("bay_doors", [])):
        number(file, "shape.bay_doors[%d]" % i, door, float)
    if not isinstance(shape.get("wires", False), bool):
        refuse(file, "shape.wires", "true or false expected")
    if not isinstance(shape.get("seams", False), bool):
        refuse(file, "shape.seams", "true or false expected")
    if shape["canvas"] not in Z.CANVAS:
        refuse(file, "shape.canvas", "%s expected" % " or ".join(Z.CANVAS))
    if shape["engine"] not in Z.ENGINES:
        refuse(file, "shape.engine", "%s expected" % " or ".join(Z.ENGINES))
    if shape["engine"] not in Z.DECKED and any(t["place"] == "engine" for t in resolved["turrets"]):
        refuse(file, "shape.engine", "a class with engine turrets takes a design with a deck (%s)" % ", ".join(Z.DECKED))
    if shape["engine"] == "shaft" and any(t["place"] == "outrigger" for t in resolved["turrets"]):
        refuse(file, "shape.engine", "an outrigger's gangway leaves a nacelle, and a shaft-driven propeller has none")
    # A gallery houses the journal's gondolas as its decks.
    journal_gondolas, built = resolved["gondolas"], sum(len(g.get("decks", [0])) for g in shape["gondolas"])
    if journal_gondolas is not None and journal_gondolas != built:
        refuse(file, "shape.gondolas", "%d built, the journal prints %d" % (built, journal_gondolas))
    per_side = sum(int(r["count"]) for r in shape["engine_rows"])
    if resolved["engines"] != 2 * per_side:
        refuse(file, "shape.engine_rows", "%d pods a side, the class has %d engines" % (per_side, resolved["engines"]))


def resolve(name):
    """The class's length, gas bags and engines as the C# reader resolves them (ZeppelinClass.Resolve), and its shape."""
    path = name if name.endswith(".json") else os.path.join(CLASSES, name + ".json")
    file = os.path.basename(path)
    with open(path, encoding="utf-8-sig") as f:
        cls = json.load(f)
    with open(os.path.join(CLASSES, "rules.json"), encoding="utf-8-sig") as f:
        rules = json.load(f)
    j, over = cls["journal"], cls.get("overrides", {})
    ft = j["length_ft"]
    length = (sum(ft) / 2 if isinstance(ft, list) else ft) * rules["feet_to_m"] * rules["journal_scale"]
    lift = j.get("lift_tons", 0)        # a class that prints none names its gas_bags in overrides
    lift = max(lift) if isinstance(lift, list) else lift
    bags = math.floor(lift / rules["tons_per_gas_bag"] + 1 - rules["gas_bag_round_up_from"])
    resolved = {"length": float(over.get("length_m", length)), "bags": int(over.get("gas_bags", bags)),
                "engines": int(over.get("engines", j["engines"])), "gondolas": j.get("gondolas"),
                "turrets": [t for t in j.get("turrets", []) for _ in range(t["count"])]}
    siege = j.get("siege_guns") or {}
    resolved.update(batteries=int(siege.get("sets", 0)), battery_guns=int(siege.get("guns", rules["battery_guns"])) if siege else 0)
    resolved["reserve"] = int(over.get("reserve", j.get("aircraft", 0) + j.get("squadrons", 0) * rules["squadron_aircraft"]))
    for i, t in enumerate(j.get("turrets", [])):
        if t.get("mount", "top") not in MOUNTS or (t.get("mount") == "ball" and t["place"] not in BALL_PLACES):
            refuse(file, "journal.turrets[%d].mount" % i, "top, or ball on an engine, outrigger, tail or side turret, expected")
    if resolved["engines"] % 2:
        refuse(file, "journal.engines", "an even count expected, the pods split evenly port and starboard")
    check_shape(file, cls.get("shape", {}), resolved, rules)
    return resolved, scaled(cls["shape"], rules["journal_scale"])


def scaled(shape, k):
    """The shape with its metres, written at the journal's size, at the size the hull is built: the envelope, the cars and
    the logo. The fittings (engines, turrets, cranes, bays) keep their own size, as planes and crews do."""
    grown = lambda d, *names: dict(d, **{n: d[n] * k for n in names})
    return dict(grown(shape, "beam", "height"), logo=grown(shape["logo"], "half"),
                gondolas=[grown(g, "width", "height") for g in shape["gondolas"]])


# ---- the hull

def profile(L, bow, stern, power, tip, nose="round"):
    """The radius at z as a share of the greatest: a bow of the nose form over the bow share of the length, a parallel
    middle, and a stern that falls as 1 - u^power over the stern share to tip. Takes a number or an array."""
    def prof(z):
        t = (np.asarray(z, dtype=float) + L) / (2 * L)
        fore = np.clip(1 - ((bow - t) / bow) ** 2, 0.0, 1.0) ** NOSES[nose]
        tail = np.clip(1 - (1 - tip) * (np.clip(t - (1 - stern), 0.0, None) / stern) ** power, 0.0, 1.0)
        r = np.where(t < bow, fore, np.where(t < 1 - stern, 1.0, tail))
        return float(r) if r.ndim == 0 else r
    return prof


class Ship:
    """A class's hull and the places of its parts, from the resolved numbers and the shape block."""

    def __init__(self, name, resolved, shape):
        self.name, self.shape = name, shape
        self.turrets = resolved["turrets"]
        self.battery_guns = resolved["battery_guns"]
        L = resolved["length"] / 2
        self.prof = profile(L, shape["bow"], shape["stern"], shape["stern_power"], shape["stern_tip"], shape.get("nose", "round"))
        sect = [float(z) for z in np.linspace(-L, L, resolved["bags"] + 1)]
        # A section whose radius falls below nine tenths at an end holds the bow or the stern's taper, and takes
        # three times the rings so the curve stays round.
        rings = [36 if min(self.prof(a), self.prof(b)) < 0.9 else 12 for a, b in zip(sect, sect[1:])]
        self.H = Z.Hull(L, shape["beam"] / 2, shape["height"] / 2, sect, self.prof, rings=rings,
                        canvas=shape["canvas"], seams=shape.get("seams", False))
        # The fin forms are drawn for the cargo zeppelin's 333 m half-length and 49 m half-height.
        self.sz, self.sr = L / 333.0, self.H.RY / 49.0

    def z(self, station):
        """A station, 0 at the bow and 1 at the stern, as z."""
        return -self.H.L + 2 * self.H.L * station

    def pods(self):
        """Each pod's middle on the starboard side and its engine's size, bow first; port mirrors it. A pod stands its
        reach off the envelope at its own height."""
        out = []
        for row in self.shape["engine_rows"]:
            n = int(row["count"])
            for i in range(n):
                z = self.z(row["from"] + (row["to"] - row["from"]) * (i / (n - 1) if n > 1 else 0.5))
                out.append((z, row["height"], row.get("size", "large")))
        skin = lambda z, h: self.H.RX * self.prof(z) * math.sqrt(max(0.0, 1.0 - (h / self.prof(z)) ** 2))
        return [(V((skin(z, h) + Z.ENG_OUT * Z.ENGINE_SIZES[size][2], h * self.H.RY, z)), size) for z, h, size in sorted(out)]

    def engine_at(self, side, n):
        p = self.pods()[n][0]
        return V((side * p[0], p[1], p[2]))

    def engine_size(self, n):
        return self.pods()[n][1]

    def condenser_top(self, at):
        """How far up the flank a shaft-driven engine's condensers climb, in degrees: 50, or to 2 m under a logo they would cross."""
        lg = self.shape["logo"]
        if abs(at[2] - self.z(lg["at"])) > lg["half"] + 6.0:
            return 50.0
        return lg["above"] - math.degrees((lg["half"] + 2.0) / (self.H.RY * self.prof(at[2])))

    def nose_seat(self):
        """Where a nose turret stands: NOSE_FROM of the length back, or on to where the bow's back has flattened to NOSE_SLOPE,
        so its seat lies on a lean bow and does not stand out of it as a hump."""
        rise = lambda z: self.H.RY * (self.prof(z + 0.5) - self.prof(z - 0.5))
        return next(z for z in np.arange(self.z(NOSE_FROM), 0.0, 0.5) if rise(z) <= NOSE_SLOPE)

    def gallery(self, station, what):
        """The gondola box under station, which a side crane or a bay door stands on."""
        for g in self.shape["gondolas"]:
            if g["from"] <= station <= g["to"]:
                return self.gondola_box(g)
        refuse(self.name + ".json", what, "station %g has no gondola under it" % station)

    def named_hooks(self):
        """Each hook's (node name, index, entry) in the class file's order, named crane_<kind> for the first of a kind and
        crane_<kind><n> after."""
        seen, out = {}, []
        for i, h in enumerate(self.shape.get("hooks", [])):
            n = seen[h["kind"]] = seen.get(h["kind"], -1) + 1
            out.append(("crane_%s%s" % (h["kind"], n or ""), i, h))
        return out

    def in_doors(self, h):
        """The bay door a trapeze h stands at the station of, as its index in the shape's bay_doors: it lowers through it.
        Else None."""
        if h["kind"] != "trapeze":
            return None
        return next((i for i, s in enumerate(self.shape.get("bay_doors", [])) if s == h["at"]), None)

    def lifts(self, h):
        """Whether trapeze h rises into the hull to stow, through a hangar bay's or a bay door's opening."""
        return self.in_bay(h) is not None or self.in_doors(h) is not None

    def in_shed(self, h):
        """Whether trapeze h stands under a freight deck's shed, where it stows behind a door in the deck."""
        car = self.car(h["at"])
        return h["kind"] == "trapeze" and car is not None and car.get("form") == "freight" and any(
            kind == "shed" and a <= self.z(h["at"]) <= b for kind, a, b in self.loads(car))

    def front(self):
        """The gondola nearest the bow, which carries the bridge."""
        return min(self.shape["gondolas"], key=lambda g: g["from"]) if self.shape["gondolas"] else None

    def openings(self, g):
        """The stretches of car g's floor (z0, z1) a gondola turret keeps clear of: each bay door's, hangar bay's and
        trapeze's door or folded boom."""
        out = [(self.z(s) - Z.BAY_DOOR[0] - Z.BAY_RIM, self.z(s) + Z.BAY_DOOR[0] + Z.BAY_RIM) for s in self.shape.get("bay_doors", []) if self.car(s) is g]
        out += [(self.z(h["at"]) - Z.BAY[1] - Z.BAY_RIM, self.z(h["at"]) + Z.BAY[1] + Z.BAY_RIM) for h in self.shape.get("hangars", []) if self.car(h["at"]) is g]
        # A trapeze rising through a bay's opening needs none of its own.
        return out + [(self.z(h["at"]) - Z.TRAPEZE_DOOR[0], self.z(h["at"]) + Z.TRAPEZE_DOOR[1])
                      for _, _, h in self.named_hooks() if h["kind"] == "trapeze" and self.car(h["at"]) is g and not self.lifts(h)]

    def in_bay(self, h):
        """The hangar bay a trapeze h stands at the station of, as hangars() gives it: it hangs in that bay. Else None."""
        if h["kind"] != "trapeze":
            return None
        return next((bay for bay, at in zip(hangars(self), self.shape.get("hangars", [])) if at["at"] == h["at"]), None)

    def car(self, station):
        """The first gondola over station, or None."""
        return next((g for g in self.shape["gondolas"] if g["from"] <= station <= g["to"]), None)

    def floor_doors(self, g):
        """The doors in car g's floor as (leaf stem, z0, z1): each trapeze's over a gallery and each hangar bay's over it."""
        out = [(name, self.z(h["at"]) - Z.TRAPEZE_DOOR[0], self.z(h["at"]) + Z.TRAPEZE_DOOR[1])
               for name, _, h in self.named_hooks() if h["kind"] == "trapeze" and self.car(h["at"]) is g and ("decks" in g or self.in_shed(h)) and not self.in_bay(h)]
        return out + [(node, z - Z.BAY[1], z + Z.BAY[1]) for node, _, _, z, _, car in hangars(self) if car is g]

    def floor_ring(self, g):
        """Car g's section as a function of z, along its full length: a gallery's, or a plain car's floor."""
        x, y0, y1, _, _ = self.gondola_box(g)
        if "decks" in g:
            return lambda z: Z.gallery_ring(self.H, x, y1, y1 - y0, z)
        return lambda z: [V((x, y0, z)), V((0.0, y0, z)), V((-x, y0, z))]

    def floor_leaves(self, g):
        """Car g's floor door leaves over floor_ring as the kit's hull_door takes them, starboard first."""
        return Z.GALLERY_FLOOR if "decks" in g else BOX_FLOOR

    def box_ends(self, g):
        """A car's straight stretch, between its shaped ends: the flat floor and straight walls a part mounts on."""
        x, y0, y1, z0, z1 = self.gondola_box(g)
        if "decks" in g:
            return z0 + Z.GALLERY_BOW[0] * (z1 - z0), z1 - Z.GALLERY_STERN[0] * (z1 - z0)
        if g.get("form") == "tiered":
            _, yb, yt, za, zb = Z.tiers(x, y0, y1, z0, z1)[-1]
            return za + Z.TIER_NOSE * (yt - yb), zb - Z.TIER_NOSE * (yt - yb)
        (nose, n_h), (tail, t_h) = GONDOLA_ENDS[g.get("form", "box")]
        return z0 + min(nose * (z1 - z0), n_h * (y1 - y0)), z1 - min(tail * (z1 - z0), t_h * (y1 - y0))

    def loads(self, g):
        """A freight deck's loads as (kind, fore end, aft end)."""
        return [(load["kind"], self.z(load["from"]), self.z(load["to"])) for load in g.get("loads", [])]

    def gondola_hulls(self, g):
        """A gondola's collision hulls: its skin and its struts up to the envelope, or a freight or tiered one's parts, which
        are also its stand-in far off."""
        x, y0, y1, z0, z1 = self.gondola_box(g)
        if g.get("form") == "freight":
            return Z.freight_hulls(self.H, x, y0, y1, z0, z1, self.loads(g))
        if g.get("form") == "tiered":
            return Z.tier_hulls(x, y0, y1, z0, z1)
        m = Mesh()
        if "decks" in g:
            Z.gallery(m, self.H, x, y0, y1, z0, z1, [(self.z(a), self.z(b)) for a, b in g["decks"]])
        else:
            za, zb = self.box_ends(g)
            box(m, -x, x, y0, y1, za, zb, PL, top=True, bottom=True)
            car_ends(m, self, g)
        m = Z.plates(m)
        for p, q, t in car_struts(self, g) if "decks" not in g else []:
            beam(m, p, q, PL, t)
        return [m]

    def side_doors(self, g):
        """The doors in car g's walls as (leaf name, flank, z0, z1, bottom, top): each side crane's beside it."""
        out = []
        for name, i, h in self.named_hooks():
            if h["kind"] == "side" and self.car(h["at"]) is g:
                flank, (gx, gy0, gy1) = FLANKS[h["flank"]], self.gondola_box(g)[:3]
                out.append((name + DOOR_LEAVES[0 if flank > 0 else 1], flank) + Z.side_doorway(self.side_point(g, h), gx, gy1))
        return out

    def side_point(self, g, h):
        """A side crane's hook point, drawn to starboard, off car g's wall: 11 m under its floor and as far out as clears
        its flank's engines, propellers and outrigger, pod, side and boom turrets over their guns' sweep (zeppelin_kit.side_out)."""
        gx, gy0 = self.gondola_box(g)[:2]
        y, z, flank = gy0 - 11.0, self.z(h["at"]), FLANKS[h["flank"]]
        parts = [(flank * at[0], at[1], at[2], Z.disc(self.engine_size(n))) for n in range(len(self.pods())) for at in [self.engine_at(flank, n)]]
        parts += [(flank * at[0], at[1], at[2], sweep(Z.design_of(t, OUTRIGGER_BASE), Z.OUTRIGGER_TURRET if t["place"] in ("outrigger", "boom") else 1.0))
                  for _, _, t, at, *_ in mounts(self) if t["place"] in ("outrigger", "pod", "side", "boom") and at[0] * flank > 0]
        return (Z.side_out(gx, parts, y, z), y, z)

    def hooks(self):
        """Each hook's (node name, kind, flank, (mesh, arm, pivot, col, hoist), hook point) in the class file's order. A
        trapeze over a gallery stows behind a door in its floor; a side crane stows in its car behind a door in the wall."""
        out = []
        for name, i, h in self.named_hooks():
            kind, z, flank = h["kind"], self.z(h["at"]), FLANKS.get(h.get("flank"), 1)
            if kind == "side":
                at = "shape.hooks[%d].at" % i
                gx, gy0, gy1 = self.gallery(h["at"], at)[:3]
                car = self.car(h["at"])
                if "decks" in car or car.get("form") in ("freight", "tiered"):
                    refuse(self.name + ".json", at, "a side crane stands in a plain car's wall, and the gondola at station %g is another form" % h["at"])
                point = self.side_point(car, h)
                z0, z1, yb, yt = Z.side_doorway(point, gx, gy1)
                if yb < gy0 + 0.7:
                    refuse(self.name + ".json", at, "the car at station %g is %g m tall, a side crane's jib needs %g" % (h["at"], gy1 - gy0, gy1 - yb + 0.7))
                ends = self.box_ends(car)
                if not ends[0] <= z0 < z1 <= ends[1]:
                    refuse(self.name + ".json", at, "the side crane's door runs past the car's straight stretch, %.1f to %.1f" % ends)
                part = Z.crane_side(point, gx, gy1, flank)
                point = (flank * point[0], point[1], z)
            elif kind == "trapeze":
                car = self.car(h["at"])
                fy = self.gondola_box(car)[1] if car else self.H.under(0.0, z)
                bay, doors = self.in_bay(h), self.in_doors(h)
                if bay:
                    fy, hx, hung = bay[2], bay[4], bay[5] is None
                    fy -= Z.BAY[2] if hung else 0.0
                elif doors is not None:
                    # Through a bay door, between guide beams across its opening, as in a hangar bay.
                    hx = self.gondola_box(car)[0] - 0.5
                point = (0.0, fy - 13.5, z)
                if bay or doors is not None:
                    part = Z.crane_trapeze(point, fy + 1.0, bay=hx)
                elif car and ("decks" in car or self.in_shed(h)):
                    first, last = self.floor_leaves(car)[0][0], self.floor_leaves(car)[-1][1]
                    py = fy + Z.TRAPEZE_RISE
                    well = Z.door_well(self.floor_ring(car), z - Z.TRAPEZE_DOOR[0], z + Z.TRAPEZE_DOOR[1], first, last, py + Z.TRAPEZE_HEAD)
                    part = Z.crane_trapeze(point, py, lambda x, zz, c=py + Z.TRAPEZE_HEAD: c, well)
                elif car:
                    part = Z.crane_trapeze(point, fy - Z.TRAPEZE_HANG, lambda x, zz, c=fy + 0.4: c)
                else:
                    part = Z.crane_trapeze(point, fy - Z.TRAPEZE_HANG, lambda x, zz: self.H.under(x, zz) + 0.4)
            else:
                point = (0.0, -28.2, z)
                skin = lambda zz: self.H.RY * self.H.prof(zz)
                door, _, walk = Z.stern_door(z, skin)
                reach = Z.stern_door_fin(self.shape["fins"], door, walk, self.sz, self.sr)
                if reach > -2.0:
                    refuse(self.name + ".json", "shape.hooks[%d]" % i, "the %s tail's spine fin reaches %.1f m past the stern crane's doorway" % (self.shape["fins"], reach))
                part = Z.crane_stern(point, skin)
            out.append((name, kind, flank, part, point))
        return out

    def gondola_box(self, g):
        """A gondola's (half-width, bottom, top, bow z, stern z): its top level with the envelope's lowest point
        over its length."""
        z0, z1 = self.z(g["from"]), self.z(g["to"])
        top = min(self.H.under(0.0, z) for z in np.linspace(z0, z1, 9)) + 0.5
        return g["width"] / 2, top - g["height"], top, z0, z1


def car_ends(m, ship, g, chin=False):
    """A plain car's two shaped ends into m; with chin, a streamlined nose glazed under its keel."""
    (x, y0, y1, z0, z1), (za, zb) = ship.gondola_box(g), ship.box_ends(g)
    if g.get("form", "box") == "streamlined":
        Z.streamlined_ends(m, x, y0, y1, z0, za, zb, z1, lambda z: ship.H.under(0.0, z) + 0.5, chin)
    else:
        taper_box(m, x, y0, y1, za, z0, BOX_NOSE, PL)
        taper_box(m, x, y0, y1, zb, z1, (0.55, 0.65), PL)


def car_struts(ship, g):
    """A plain car's struts up to the envelope as (foot, head, thickness)."""
    H, (x, _, y1, _, _), (za, zb) = ship.H, ship.gondola_box(g), ship.box_ends(g)
    out = []
    for s in (-1, 1):
        for z in np.arange(za, zb + 0.1, 12.0):
            hx = min(0.6 * H.RX * ship.prof(z), x + 6.0)
            out.append(((s * (x - 0.8), y1, z), (s * hx, H.under(hx, z) + 0.5, z), 0.6))
    return out


def gondola(m, ship, g):
    """A car slung under the envelope: a plated body with tapered ends, a row of windows each side, and struts up. A
    car with decks is the kit's gallery. Returns the hull door leaves in its floor and walls, (mesh, hinge, side) by node."""
    H = ship.H
    x, y0, y1, z0, z1 = ship.gondola_box(g)
    floor = ship.floor_doors(g)
    front = g is ship.front()
    named = lambda pairs: {stem + leaf: part for (stem, _, _), pair in zip(floor, pairs) for leaf, part in zip(DOOR_LEAVES, pair)}
    if "decks" in g:
        ends = (z0 + Z.GALLERY_BOW[0] * (z1 - z0), z1 - Z.GALLERY_STERN[0] * (z1 - z0))
        for stem, a, b in floor:
            if not ends[0] <= a < b <= ends[1]:
                refuse(ship.name + ".json", "shape.gondolas", "%s's door runs into the gallery's tapered end" % stem)
        return named(Z.gallery(m, H, x, y0, y1, z0, z1, [(ship.z(a), ship.z(b)) for a, b in g["decks"]], [d[1:] for d in floor]))
    if g.get("form") in ("freight", "tiered"):
        if any(stem.startswith("hangar") for stem, _, _ in floor):
            refuse(ship.name + ".json", "shape.hangars", "a %s gondola has no hold for a hangar bay" % g["form"])
        if g["form"] == "freight":
            # A trapeze under a shed stows up into it behind a door in the deck.
            Z.freight(m, H, x, y0, y1, z0, z1, ship.loads(g), Z.seeded(ship.name, "loads"), doors=[d[1:] for d in floor])
            return named(Z.hull_door(ship.floor_ring(g), a, b, BOX_FLOOR, (0.0, y0 + Z.FREIGHT_DECK / 2), PL) for _, a, b in floor)
        Z.tiered(m, H, x, y0, y1, z0, z1, front)
        return {}
    za, zb = ship.box_ends(g)
    walls = ship.side_doors(g)
    for stem, a, b in floor:
        if not za <= a < b <= zb:
            refuse(ship.name + ".json", "shape.gondolas", "%s's door runs into the car's tapered end" % stem)
    # A bay door's opening in the floor, with its well over it (build() hangs its leaves).
    bays = [(ship.z(s) - Z.BAY_DOOR[0], ship.z(s) + Z.BAY_DOOR[0]) for s in ship.shape.get("bay_doors", []) if ship.car(s) is g]
    if floor or walls or bays:
        Z.open_box(m, x, y0, y1, za, zb, [d[1:] for d in floor] + bays, walls)
    else:
        box(m, -x, x, y0, y1, za, zb, PL, top=True, bottom=True)
    car_ends(m, ship, g, front)
    h = y1 - y0
    if g.get("form", "box") != "streamlined":
        (Z.macon_nose if front else Z.taper_windows)(m, x, y0, y1, za, z0, BOX_NOSE)
    # Floors of panes along each wall, the band's and as many under it as clear the rail, a floor band between each two.
    rows, (w, pitch) = Z.car_floors(h), Z.WINDOW
    for s in (-1, 1):
        for z in np.arange(za + 3.0, zb - 1.0, pitch):
            if any(f == s and d0 - pitch / 2 < z < d1 + pitch / 2 for _, f, d0, d1, _, _ in walls):
                continue
            Z.car_windows(m, (s * x, y0, z), (s, 0, 0), -w / 2, w / 2, rows)
            for lo, hi in Z.ledges(rows):
                K.obox(m, (s * x, y0, z), (s, 0, 0), -pitch / 2, pitch / 2, lo, hi, 0, Z.LEDGE[1], ST)
        K.obox(m, (s * x, y0, (za + zb) / 2), (s, 0, 0), -(zb - za) / 2, (zb - za) / 2, 0, Z.CAR_RAIL, 0, 0.4, ST)
    for p, q, t in car_struts(ship, g):
        beam(m, p, q, ST, t)
    leaves = named(Z.hull_door(ship.floor_ring(g), a, b, BOX_FLOOR, (0.0, y0 + h / 2), PL) for _, a, b in floor)
    for leaf, f, *door in walls:
        leaves[leaf] = Z.wall_door(m, x, f, door)
    return leaves



PLACES = ("engine", "outrigger", "pod", "nose", "tail", "dorsal", "gondola", "side", "boom")
# The side and boom turrets' stations where the class file names none, at the waist: where the original's hulls of four
# a side carry theirs. Other counts spread over the same run.
SIDE_SPOTS = (0.1, 0.39, 0.6, 0.81)
SIDE_OUT = 4.7   # a top side turret's platform middle out from the envelope, at the end of its gangway
BOOM_OUT = 15.0  # a boom turret's guns' pivot out from the envelope, the original's 20 m off its 43 m hull brought to ours
BOOM_HALF = 1.5  # the room a boom keeps from what stands beside it, its gangway's half-width and a hand's reach
COLLAR_SHOW = 0.2   # how much of a seat's collar stands over the envelope where it rises behind the seat


def seated(ship):
    """The engine pods, as (side, n), whose nacelles carry a turret, one a turret: the first half of them on the port
    side's first pods, the rest on the starboard side's. ZeppelinRigger.Arm reads them back the same way."""
    count = sum(1 for t in ship.turrets if t["place"] == "engine")
    return [(-1, n) for n in range((count + 1) // 2)] + [(1, n) for n in range(count // 2)]


def rigged(ship):
    """The engine pods, as (side, n), whose nacelles carry an outrigger turret, one a turret: on each side the pods after
    those seated() gives a turret, the first half of them on the port side."""
    count, e = sum(1 for t in ship.turrets if t["place"] == "outrigger"), sum(1 for t in ship.turrets if t["place"] == "engine")
    return [(-1, (e + 1) // 2 + n) for n in range((count + 1) // 2)] + [(1, e // 2 + n) for n in range(count // 2)]


def rig_out(design, size):
    """How far out from a nacelle of size an outrigger turret of a design has its platform's middle
    (zeppelin_kit.outrigger_out): a ball's guns pivot at its middle past the socket's foot and fire down to its clear
    elevation in from astern."""
    return Z.outrigger_out(size, pivot_out(design), -clear_of(design) if "_ball" in design else 0.0)


def pivot_out(design):
    """How far outboard of its platform's middle an outrigger's or a boom's guns pivot."""
    return OUTRIGGER_SOCKET[0] + sum(Z.SOCKET) * Z.OUTRIGGER_TURRET if "_ball" in design else 0.0


def side_guns(ship, place):
    """Each side or boom turret's (foot on the envelope, flank), one a turret of place in the class file's order: starboard
    and port in turn, each pair at the shape's station and height for it, or at SIDE_SPOTS at the waist."""
    n = sum(1 for t in ship.turrets if t["place"] == place)
    pairs, H = (n + 1) // 2, ship.H
    spots = ship.shape.get(place) or [{"at": float(np.interp(k / (pairs - 1) if pairs > 1 else 0.5, np.linspace(0.0, 1.0, len(SIDE_SPOTS)), SIDE_SPOTS)), "height": 0.0} for k in range(pairs)]
    out = []
    for j in range(n):
        side, z = 1 if j % 2 == 0 else -1, ship.z(spots[j // 2]["at"])
        y = spots[j // 2]["height"] * H.RY * ship.prof(z)
        out.append((V((Z.flank(H, side, y, z, 1.0), y, z)), side))
    return out


def side_clear(ship, j, t, at):
    """Refuses side or boom turret j, its foot at at, where its guns' sweep meets an engine, a gun pod or a siege gun, or its
    foot stands on an engine's struts or condensers. A boom also keeps clear of them itself, and of a siege gun's fire."""
    design, ball, boom = Z.design_of(t, OUTRIGGER_BASE), t.get("mount") == "ball", t["place"] == "boom"
    foot, side = side_guns(ship, t["place"])[j]
    f = 1.0 if ball and not boom else Z.OUTRIGGER_TURRET
    guns = V(at) + (Z.socket_frame(socket(ship, t, at)) if ball else np.eye(3)) @ V(kit_part(Z.part_id(design, f))[1]["gun_at"])
    where, near = (ship.name + ".json", "shape." + t["place"]), lambda q, p, half: np.linalg.norm(q - V((p[0], p[1], np.clip(q[2], p[2] - half, p[2] + half))))
    say = "%s turret %d at station %.3f " % (t["place"], j, (at[2] + ship.H.L) / (2 * ship.H.L))
    engines, cannon = [(n, ship.engine_at(side, n), ship.engine_size(n)) for n in range(len(ship.pods()))], [g for _, _, s, gs in batteries(ship) if s == side for g in gs]
    for n, p, size in engines:
        if min(np.linalg.norm(foot - V(q)) for _, _, q in Z.legs(ship.H, p, side, size, ship.shape["engine"], ship.condenser_top(p))) < 4.0:
            refuse(*where, say + "stands on the struts of " + Z.engine_name(side, n))
    for part, q, reach in [("guns", guns, gun_reach(design, f))] + [("boom", foot + (V(at) - foot) * u, BOOM_HALF) for u in np.linspace(0.0, 1.0, 9) if boom]:
        fouls = [("gun pod", near(q, p, Z.POD_HALF) - 5.2) for p, _ in gun_pods(ship)] + [("siege gun " + g[0], near(q, g[4], 0.0) - 3.0) for g in cannon]
        fouls += [(Z.engine_name(side, n), near(q, p, Z.ENG_HALF * Z.ENGINE_SIZES[size][1]) - Z.disc(size)) for n, p, size in engines]
        fouls += [("the fire of siege gun " + g[0], float(Z.foul_cone("", g[4], (side, 0.0, 0.0), 45.0)[1](q))) for g in cannon if boom]
        for name, room in fouls:
            if room < reach:
                refuse(*where, say + "brings its %s into %s, %.1f m short" % (part, name, reach - room))


def boom_out(design):
    """How far out from the envelope a boom has its platform's middle."""
    return BOOM_OUT - pivot_out(design)


def walk_part(pid):
    """A turret's gangway as a kit part, walk_<engine size>_<turret design>, about its nacelle's middle and running out to
    +X, or walk_hull_<turret design> for a side turret's and walk_boom_<turret design> for a boom, about the envelope's
    flank: a ball's socket stands at its end, and any other turret takes its platform's seat."""
    _, size, design = pid.split("_", 2)
    hull = size in ("hull", "boom")
    out, m = SIDE_OUT if size == "hull" else boom_out(design) if hull else rig_out(design, size), Mesh()
    Z.outrigger_walk(m, (0.0, 0.0, 0.0), 1, 0.0 if hull else Z.ENGINE_SIZES[size][0], out, bracket_reach(design, Z.OUTRIGGER_TURRET), Z.BOOM_KEEL if size == "boom" else Z.WALK_KEEL)
    if "_ball" not in design:
        seat = Mesh()
        Z.turret_seat(seat, V((out, 0.0, 0.0)), r=Z.DECK_SEAT, k=PL)
        K.put(m, Z.sized(seat, V((out, 0.0, 0.0)), (Z.OUTRIGGER_TURRET, Z.OUTRIGGER_TURRET)))
    return {"body": m, "col": K.col_box(0.0 if hull else 2.0, out + Z.OUTRIGGER_DECK, -0.8, 0.0, -1.0, 1.0)}, {}


def socket(ship, t, at):
    """The way a ball turret's socket opens, out of its mount, or None for a turret on top of its mount. A side turret's
    opens square to the envelope, so the hull curves away from its guns on every side."""
    if t.get("mount") != "ball":
        return None
    if t["place"] == "side":
        return ship.H.normal(math.copysign(1.0, at[0]), at[1], at[2])
    return {"engine": (0.0, 1.0, 0.0), "tail": (0.0, 0.0, 1.0)}.get(t["place"], (math.copysign(1.0, at[0]), 0.0, 0.0))


_TAIL = {}


def tail_mount(ship, t):
    """The tail turret t's gangway as (doorway z, its housing's forward end, the platform's middle z, a bracket's reach or
    None), the platform as near the stern's point as keeps the part's guns and body off the fins (zeppelin_kit.tail_platform)."""
    if ship.name not in _TAIL:
        design, f = Z.design_of(t, OUTRIGGER_BASE), Z.OUTRIGGER_TURRET
        points = kit_part(Z.part_id(design, f))[1]
        ball = t.get("mount") == "ball"
        frame = Z.socket_frame((0.0, 0.0, 1.0)) if ball else Z.turret_frame(False, True)
        foot = V((0.0, OUTRIGGER_SOCKET[1], OUTRIGGER_SOCKET[0])) if ball else V((0.0, 0.0, 0.0))
        cone = 90.0 - clear_of(design) if ball else 90.0
        zp = Z.tail_platform(ship.H, Z.fins(ship.shape["fins"], ship.sz, ship.sr), V((0.0, Z.TAIL_DECK, 0.0)) + foot + frame @ V(points["gun_at"]),
                             gun_reach(design, f), gun_reach(design, f, ("cupola",)), cone)
        _TAIL[ship.name] = Z.tail_door(ship.H) + (zp, bracket_reach(design, f))
    return _TAIL[ship.name]


def spread(ship, g, lo, hi, n, k):
    """The k-th of n gondola turrets spread evenly along car g's floor from lo to hi, over the stretches left once each
    opening in the floor (Ship.openings) is kept a seat's reach clear of."""
    reach, free = Z.SEAT[0] + 1.0, [(lo, hi)]
    for a, b in ship.openings(g):
        free = [(p, q) for c, d in free for p, q in ((c, min(d, a - reach)), (max(c, b + reach), d)) if q >= p]
    if not free:
        refuse(ship.name + ".json", "journal.turrets", "car %g to %g has no floor clear of its openings for a gondola turret" % (g["from"], g["to"]))
    t = sum(q - p for p, q in free) * (k + 0.5) / n
    for p, q in free:
        if t <= q - p or (p, q) == free[-1]:
            return p + min(t, q - p)
        t -= q - p


def gun_pods(ship):
    """Each gun pod's middle, one a pod turret in the class file's order: starboard and port in turn, each pair at a station
    spread evenly from 30% to 70% of the length, POD_HEIGHT under the waist, as far out as an engine's nacelle."""
    n = sum(1 for t in ship.turrets if t["place"] == "pod")
    pairs, H, out = (n + 1) // 2, ship.H, []
    for j in range(n):
        side, z = 1 if j % 2 == 0 else -1, ship.z(0.3 + 0.4 * (j // 2 + 0.5) / pairs)
        at = V((side * (H.RX * ship.prof(z) + Z.POD_OUT), Z.POD_HEIGHT * H.RY, z))
        for engine in [ship.engine_at(s, k) for s in (-1, 1) for k in range(len(ship.pods()))]:
            if np.linalg.norm(engine - at) < Z.ENG_HALF + Z.POD_HALF:
                refuse(ship.name + ".json", "journal.turrets", "gun pod %d at station %.3f runs into an engine's nacelle" % (j, (z + H.L) / (2 * H.L)))
        out.append((at, side))
    return out


def on_engine(ship, j):
    """What brings engine turret j, placed on a nacelle as drawn, down onto its engine: point in, point out, and the
    share of its size it keeps."""
    pod = seated(ship)[j]
    at, w = ship.engine_at(*pod), Z.ENGINE_SIZES[ship.engine_size(pod[1])][0]
    return lambda p: tuple(at + (V(p) - at) * w), w


def mounts(ship):
    """Each turret's (node prefix, number, turret, seat, ventral, aft, foot) in the class file's order, foot(x, z) the
    surface its seat stands on (none under a gondola, whose floor is flat). Gun and flak turrets are numbered apart.
    engine: on the deck of a pod's nacelle, one each, in the rigger's pod order (leng1.., then reng1..); outrigger: on a
    platform at the end of a gangway off a pod's nacelle, or a ball at its outer tip, one each on the pods after those (rigged); pod: on a gun pod
    of its own (gun_pods); side: on the envelope's flank (side_guns), a ball in a drum standing in it, any other on the
    platform of a short gangway; boom: at the end of a girder boom of its own off the flank, as an outrigger's; nose: on the bow's back; tail: on the platform of a gangway past the stern's point, or a ball
    at its end, looking aft; dorsal: spread along the spine; gondola: under the gondolas' straight stretch, dealt in turn and spread
    along each."""
    H, turrets, cars = ship.H, ship.turrets, ship.shape["gondolas"]
    total = {p: sum(1 for t in turrets if t["place"] == p) for p in PLACES}
    pods = [(side, n) for side in (-1, 1) for n in range(len(ship.pods()))]
    for place, most in (("engine", len(pods)), ("outrigger", len(pods)), ("nose", 1), ("tail", 1), ("gondola", total["gondola"] if cars else 0)):
        if total[place] > most:
            refuse(ship.name + ".json", "journal.turrets", "%d %s turret(s), the hull has room for %d" % (total[place], place, most))
    if max(n for _, n in rigged(ship) + [(0, -1)]) >= len(pods) // 2:
        refuse(ship.name + ".json", "journal.turrets", "%d engine and %d outrigger turret(s), the hull has %d pods a side" % (total["engine"], total["outrigger"], len(pods) // 2))
    if total["tail"] and any(h["kind"] == "stern" for h in ship.shape.get("hooks", [])):
        refuse(ship.name + ".json", "journal.turrets", "a tail turret's gangway and a stern crane's boom both leave the stern's point")
    envelope = lambda x, z: -H.under(x, z)
    gun = gun_pods(ship)
    seen, number, out = dict.fromkeys(total, 0), {"gun": 0, "flak": 0}, []
    for t in turrets:
        place, j = t["place"], seen[t["place"]]
        seen[place] += 1
        ventral, aft, foot, ball = False, False, None, t.get("mount") == "ball"
        if place == "engine":
            # On the nacelle as drawn; build() brings the turret down with its engine (on_engine).
            at = ship.engine_at(*seated(ship)[j]) + V(Z.ENGINE_SEAT)
            foot = Z.nacelle_body(ship.engine_at(*seated(ship)[j])).top
        elif place == "outrigger":
            side, n = rigged(ship)[j]
            at = ship.engine_at(side, n) + V((side * rig_out(Z.design_of(t, OUTRIGGER_BASE), ship.engine_size(n)), 0.0, 0.0))
            if ball:
                # In a socket at the platform's outer tip, so only a cone back into the platform is out of its reach.
                at = at + V(OUTRIGGER_SOCKET) * V((side, 1.0, 1.0))
        elif place in ("side", "boom"):
            at, side = side_guns(ship, place)[j]
            if place == "boom":
                at = at + V((side * boom_out(Z.design_of(t, OUTRIGGER_BASE)), 0.0, 0.0)) + (V(OUTRIGGER_SOCKET) * V((side, 1.0, 1.0)) if ball else 0.0)
            elif not ball:
                at = at + V((side * SIDE_OUT, 0.0, 0.0))
            side_clear(ship, j, t, at)
        elif place == "pod":
            at, foot = gun[j][0] + V((0.0, Z.POD_SEAT, 0.0)), Z.pod_body(gun[j][0]).top
        elif place == "tail":
            at, aft = V((0.0, Z.TAIL_DECK, tail_mount(ship, t)[2])), True
            if ball:
                # In a socket past the platform's middle, opening aft, as an outrigger's opens outboard.
                at = at + V((0.0, OUTRIGGER_SOCKET[1], OUTRIGGER_SOCKET[0]))
        elif place in ("nose", "dorsal"):
            z = ship.nose_seat() if place == "nose" else ship.z(ship.shape["dorsal"][j] if "dorsal" in ship.shape else 0.25 + 0.4 * (j + 0.5) / total["dorsal"])
            # Raised only as far as keeps COLLAR_SHOW of the level collar over the envelope at its back, as on a steep bow.
            rim = max(envelope(Z.SEAT[1] * math.cos(a), z + Z.SEAT[1] * math.sin(a)) for a in np.linspace(0.0, 2 * math.pi, 29))
            at, foot = V((0.0, max(envelope(0.0, z), rim + COLLAR_SHOW - Z.COLLAR[1]), z)), envelope
        else:
            g = j % len(cars)
            x, y0 = ship.gondola_box(cars[g])[:2]
            za, zb = ship.box_ends(cars[g])
            on = len(range(g, total["gondola"], len(cars)))
            at, ventral = V((0.0, y0, spread(ship, cars[g], za, zb, on, j // len(cars)))), True
            if cars[g].get("form") == "freight":
                # The first hangs under the control car, the rest along the deck aft of it.
                yb, _, ca, cb = Z.freight_car(y0, za)
                at = V((0.0, yb, (ca + cb) / 2)) if j < len(cars) else V((0.0, y0, spread(ship, cars[g], cb, zb, on - 1, j // len(cars) - 1)))
        out.append(("flak_" if t["kind"] == "flak" else "", number[t["kind"]], t, at, ventral, aft, foot))
        number[t["kind"]] += 1
    return out


def batteries(ship):
    """Each battery's (node, action, side, guns), port first and bow first on each flank, guns as the kit's battery()
    gives them with each gun's node name. A battery listing a station a gun stands one gun at each."""
    out = []
    for side, s in ((-1, "l"), (1, "r")):
        places = sorted(ship.shape.get("batteries", []), key=lambda b: min(b["at"]) if isinstance(b["at"], list) else b["at"])
        for b, place in enumerate(places):
            y = place["height"] * ship.H.RY
            if isinstance(place["at"], list):
                guns = [gun for station in sorted(place["at"]) for gun in Z.battery(ship.H, side, ship.z(station), y, 1)]
            else:
                guns = Z.battery(ship.H, side, ship.z(place["at"]), y, ship.battery_guns)
            named = [("%sbroad%d" % (s, b * ship.battery_guns + i + 1),) + gun for i, gun in enumerate(guns)]
            out.append(("%sbattery%d" % (s, b + 1), "deploy_%sbattery%d" % (s, b + 1), side, named))
    return out


def hangars(ship):
    """Each hangar bay's (node, action, floor, z, half-width of its opening, car) in the class file's order: in the
    floor of the gondola under its station, else under the envelope's keel. car is the gallery or car whose floor holds it
    behind a door, one tall enough for the well, else None."""
    out = []
    for i, h in enumerate(ship.shape.get("hangars", [])):
        z = ship.z(h["at"])
        car = ship.car(h["at"])
        if car:
            gx, gy0, gy1 = ship.gondola_box(car)[:3]
            fy, hx = gy0, min(Z.BAY[0], gx - Z.BAY_RIM)
            za, zb = ship.box_ends(car)
            if not za <= z - Z.BAY[1] - Z.BAY_RIM < z + Z.BAY[1] + Z.BAY_RIM <= zb:
                refuse(ship.name + ".json", "shape.hangars[%d]" % i, "the bay runs past the car's flat floor, %.1f to %.1f" % (za, zb))
            car = car if "decks" in car or gy1 - gy0 > Z.BAY[2] + 3.5 else None
        else:
            fy, hx = ship.H.under(0.0, z), Z.BAY[0]
        out.append(("hangar%d" % i, "open_hangar%d" % i, fy, z, hx, car))
    return out


def beams(runs):
    """The hull of square beams, each (from, to, thickness)."""
    m = Mesh()
    for p, q, t in runs:
        beam(m, p, q, 0, t)
    return m


def build(ship):
    """Every mesh of the file by node name, in two atlas sets, the marks (empties) and the canvas faces."""
    H, shape = ship.H, ship.shape
    near = Mesh()
    doors = {}
    for g in shape["gondolas"]:
        doors.update(gondola(near, ship, g))
    form = shape["fins"]
    hull_set = {"near0": near, "fins": Z.fins(form, ship.sz, ship.sr)}
    # A car's door leaves are its own skin, so they bake on the hull's atlas and take a gallery's paint.
    door_leaves = ship.door_leaves = doors
    hull_set.update((name, mesh) for name, (mesh, _, _) in door_leaves.items())
    pods = len(ship.pods())
    mid, far = H.stand_in(Mesh(), 24, 20), H.stand_in(Mesh(), 12, 10)
    for g in shape["gondolas"]:
        x, y0, y1, z0, z1 = ship.gondola_box(g)
        for m in (mid, far):
            if g.get("form") in ("freight", "tiered"):
                for hull in ship.gondola_hulls(g):
                    lo, hi = np.min([p for pts, _, _ in hull.faces for p in pts], axis=0), np.max([p for pts, _, _ in hull.faces for p in pts], axis=0)
                    box(m, lo[0], hi[0], lo[1], hi[1], lo[2], hi[2], PL, bottom=True)
            else:
                box(m, -x, x, y0, y1, z0, z1, CV if "decks" in g else PL, top=False, bottom=True)
    masts = [(ship.z(mast["at"]), MASTS[mast["on"]]) for mast in shape.get("masts", [])]
    for z, up in masts:
        Z.mast(near, H, z, up)
    hull_set.update(mid=mid, far=far)
    for si in range(len(H.sect) - 1):
        hull_set["envelope%d" % si] = H.envelope(si)
        hull_set["frame%d" % si] = H.frame(si)
    # An engine is the kit's whole: its nacelle, what holds it on the envelope and its box in the mid stand-in (placed), so
    # another engine, size or station changes the mounts file and no bake.
    fit, marks, placed = {}, {}, []
    seats = seated(ship)
    for side in (-1, 1):
        for n in range(pods):
            name, at, seat, size = Z.engine_name(side, n), ship.engine_at(side, n), (side, n) in seats, ship.engine_size(n)
            placed.append((name, "nacelle_%s_%s_%s" % (shape["engine"], size, "seated" if seat else "plain"), np.eye(3), V(at), None))
            placed += [(name, pid, frame, foot, None) for pid, frame, foot in Z.legs(H, at, side, size, shape["engine"], ship.condenser_top(at))]
            placed += [("mid", "strut_steel", *Z.laid(p, q, t, t), None) for p, q, t in Z.stand_in_runs(H, at, side, size, shape["engine"])]
    # The gun pods are fixed structure, built into near0 with the seats.
    for at, side in gun_pods(ship):
        Z.gun_pod(near, H, at, side)
        Z.nacelle_stand_in(mid, H, at, side)
    battery_cols = {}
    for node, _, _, guns in batteries(ship):
        marks[node] = tuple(np.mean([muzzle for _, _, _, _, muzzle, _, _ in guns], axis=0))
        for gun, mesh, door, col, _, _, casemate in guns:
            fit[gun], fit[gun + "_door"], fit[gun + "_case"], battery_cols["col_" + gun] = mesh, door, casemate, col
    turret_cols, engined, walked, boomed, walks = {}, 0, 0, 0, []
    for prefix, i, t, at, ventral, aft, foot in mounts(ship):
        # The plinth takes the material of what it stands on, so on the envelope and a gallery the owner's paint runs onto it.
        car = ship.car((at[2] + H.L) / (2 * H.L)) if t["place"] == "gondola" else None
        k = {"pod": PL, "tail": PL, "gondola": CV if car and "decks" in car else PL}.get(t["place"], CV)
        seat = Mesh()
        # The seats at these places are their parts' own, and a tail ball's socket stands in its gangway's bracket.
        if t["place"] not in ("engine", "outrigger", "side", "boom") and not (t["place"] == "tail" and t.get("mount") == "ball"):
            Z.turret_seat(seat, at, ventral, aft, foot=foot, r=Z.SEAT if t["place"] in ("nose", "dorsal", "gondola") else Z.DECK_SEAT, k=k)
        name = "%sturret%d" % (prefix, i)
        frame, size, foot_at = Z.socket_frame(socket(ship, t, at), t["place"] in ("side", "boom")) if t.get("mount") == "ball" else Z.turret_frame(ventral, aft), 1.0, V(at)
        if t["place"] == "engine":
            point, size = on_engine(ship, engined)
            engined += 1
            foot_at = V(point(at))
        elif t["place"] in ("outrigger", "tail", "boom") or (t["place"] == "side" and t.get("mount") != "ball"):
            size = Z.OUTRIGGER_TURRET
            seat = Z.sized(seat, at, (size, size))
        design = Z.design_of(t, OUTRIGGER_BASE)
        if t["place"] == "outrigger":
            side, n = rigged(ship)[walked]
            walked += 1
            walks.append(("walk_%s_%s" % (ship.engine_size(n), design), np.diag((side, 1.0, side)), V(ship.engine_at(side, n)), None))
        elif t["place"] == "side" and t.get("mount") != "ball":
            side = math.copysign(1.0, at[0])
            walks.append(("walk_hull_" + design, np.diag((side, 1.0, side)), V(at) - V((side * SIDE_OUT, 0.0, 0.0)), None))
        elif t["place"] == "boom":
            foot, side = side_guns(ship, "boom")[boomed]
            boomed += 1
            walks.append(("walk_boom_" + design, np.diag((side, 1.0, side)), foot, None))
            placed += [("near0", "strut_steel", *Z.laid(p, q, Z.STAY, Z.STAY), None) for p, q in Z.boom_stays(H, foot, side, Z.walk_run(boom_out(design), bracket_reach(design, size)))]
            placed.append(("mid", "strut_steel", *Z.laid(foot, V(at), 0.8, 1.6), None))
        elif t["place"] == "tail":
            Z.tail_walk(near, *tail_mount(ship, t))
        K.put(near, seat)
        if design not in Z.DESIGNS:
            refuse(ship.name + ".json", "journal.turrets", "%s's part %r is no kit design (one of %s)" % (name, design, ", ".join(Z.DESIGNS)))
        placed.append((name, Z.part_id(design, size), frame, foot_at, design))
    # Each placed part's pieces and marks where the game puts them, for the review and the wires; neither is the hull's to export.
    kit_fit, kit_marks = {}, dict(marks)
    for node, pid, frame, foot_at, _ in placed:
        pieces, points = kit_part(pid)
        names = Z.piece_names(node, pid)
        for piece, mesh in pieces.items():
            # A nacelle's shell keeps a name of its own, apart from its struts, for the wires' clearance (wire_fouls).
            into = node + "_shell" if piece == "shell" else names.get(piece)
            if piece != "col" and into not in (None, "mid", "near0"):
                K.put(kit_fit.setdefault(into, Mesh()), mesh, frame, foot_at)
        kit_marks.update((names[k], tuple(foot_at + frame @ V(p))) for k, p in points.items())
    # What moves once baked: each crane's arm (swing) and each door's leaves (open_doors).
    moves, lifted = [], {}
    for name, kind, flank, (mesh, arm, pivot, col, hoist), point in ship.hooks():
        fit[name], turret_cols["col_%s_arm" % name] = mesh, col
        marks["hookpoint" + name[len("crane"):]] = point
        bay = next((ship.in_bay(h) for n, _, h in ship.named_hooks() if n == name), None)
        if bay:
            lifted[bay[0]] = name
        hook = next(h for n, _, h in ship.named_hooks() if n == name)
        if ship.in_doors(hook) is not None:
            lifted["bay_door%d" % ship.in_doors(hook)] = name
        moves.append(lambda obj, name=name, kind="lift" if ship.lifts(hook) else kind, arm=arm, pivot=pivot, flank=flank, hoist=hoist: Z.swing(obj, name, kind, arm, pivot, flank, hoist))
        # A crane behind a door keys the door into its own action: shut once the arm has stowed, open before it deploys.
        for leaf in [name + s for s in DOOR_LEAVES if name + s in door_leaves]:
            _, at, side = door_leaves[leaf]
            moves.append(lambda obj, leaf=leaf, name=name, at=at, side=side, kind=kind, hoist=hoist: Z.door_motion(obj[leaf], name, at, side, Z.stow_seconds(kind, hoist)))
    for i, station in enumerate(shape.get("bay_doors", [])):
        gx, gy0, gy1 = ship.gallery(station, "shape.bay_doors[%d]" % i)[:3]
        za, zb = ship.box_ends(ship.car(station))
        if "decks" in ship.car(station) or ship.car(station).get("form") in ("freight", "tiered"):
            refuse(ship.name + ".json", "shape.bay_doors[%d]" % i, "a bay door stands in a plain car's floor")
        if not za <= ship.z(station) - Z.BAY_DOOR[0] < ship.z(station) + Z.BAY_DOOR[0] <= zb:
            refuse(ship.name + ".json", "shape.bay_doors[%d]" % i, "the bay runs past the car's flat floor, %.1f to %.1f" % (za, zb))
        left, at_l, right, at_r = Z.bay_doors(near, gx, gy0, ship.z(station), min(Z.BAY_DOOR[1], gy1 - gy0 - 1.0))
        for leaf, mesh, at, side in (("bay_door%d_l" % i, left, at_l, -1), ("bay_door%d_r" % i, right, at_r, 1)):
            fit[leaf] = mesh
            moves.append(lambda obj, leaf=leaf, at=at, side=side: (Z.hinge(obj[leaf], at), Z.open_doors(obj[leaf], side)))
            # A trapeze through the bay opens its leaves, hinged by now, in its own action.
            if "bay_door%d" % i in lifted:
                moves.append(lambda obj, leaf=leaf, name=lifted["bay_door%d" % i], side=side: Z.door_motion(obj[leaf], name, None, side, Z.stow_seconds("lift", ())))
    for node, action, fy, z, hx, car in hangars(ship):
        rng = Z.seeded(ship.name, "wreck" + node)
        if car:
            # Behind a door in a car's floor: the leaves are the car's own, the casing the well behind them.
            first, last = ship.floor_leaves(car)[0][0], ship.floor_leaves(car)[-1][1]
            well = Z.door_well(ship.floor_ring(car), z - Z.BAY[1], z + Z.BAY[1], first, last, fy + Z.BAY[2] + 3.0)
            casing, wreck, origin, col = Z.hangar_in(fy, z, hx, well, rng)
            leaves = [(node + leaf,) + door_leaves[node + leaf][1:] for leaf in DOOR_LEAVES]
        else:
            casing, wreck, doors, origin, col = Z.hangar(fy, z, hx, rng)
            leaves = [(leaf, at, side) for leaf, (_, at, side) in zip((node + "_door_l", node + "_door_r"), doors)]
        fit[node], fit[node + "_wreck"], turret_cols["col_" + node], marks[node + "_origin"] = casing, wreck, col, origin
        if not car:
            fit.update((leaf, mesh) for (leaf, _, _), (mesh, _, _) in zip(leaves, doors))
        for leaf, at, side in leaves:
            moves.append(lambda obj, leaf=leaf, action=action, at=at, side=side: Z.hangar_motion(action, obj[leaf], at, side))
            # A trapeze in the bay opens the same leaves, hinged by now, in its own action.
            if node in lifted:
                moves.append(lambda obj, leaf=leaf, name=lifted[node], side=side: Z.door_motion(obj[leaf], name, None, side, Z.stow_seconds("lift", ())))
    for i, d in enumerate(Z.debris(Z.seeded(ship.name, "debris"), 0.95 * H.RY)):
        fit["debris%d" % i] = d
    lg = shape["logo"]
    logos = {"logo_%s" % s: Z.logo_flank(H, side, lg["half"], math.radians(lg["above"]), rho=H.RY, z0=ship.z(lg["at"]))
             for s, side in (("r", 1), ("l", -1))}
    # A tail with a fin under the keel bears its logo there; one with a fin on the spine bears it on that, as a cross does.
    fin_kind = "h" if form == "fins_h" else "y" if -90.0 in Z.ARMS.get(form, ()) else "cross"
    logos.update({"logo_fin_%s" % s: Z.logo_fin(side, fin_kind, ship.sz, ship.sr, form) for s, side in (("r", 1), ("l", -1))})
    cols = {"collision%d" % i: c for i, c in enumerate(H.section_hulls())}
    for hull in [hull for g in shape["gondolas"] for hull in ship.gondola_hulls(g)] + [Z.mast_hull(H, z, up) for z, up in masts]:
        cols["collision%d" % len(cols)] = hull
    for g in [g for g in shape["gondolas"] if g.get("form") == "freight"]:
        x, y0, _, z0, z1 = ship.gondola_box(g)
        cols["collision%d" % len(cols)] = beams((p, q, 0.55) for legs in Z.freight_legs(H, x, y0, z0, z1, ship.loads(g)) for p, q in legs)
    for (x, y, z), side in gun_pods(ship):
        cols["collision%d" % len(cols)] = pod = beams(Z.strut_runs(H, (x, y, z), side))
        Z.pod_body((x, y, z)).mesh(pod, PL, ends=(0.8, 1.0))
    for t in [t for t in ship.turrets if t["place"] == "tail"]:
        door, _, zp, reach = tail_mount(ship, t)
        cols["collision%d" % len(cols)] = Z.tail_collision(door, zp, reach)
    placed += [("collision%d" % (len(cols) + i), *walk) for i, walk in enumerate(walks)]
    cols.update(turret_cols)
    cols.update(battery_cols)
    for i, spec in enumerate(Z.fin_specs(form, ship.sz, ship.sr)):
        cols["col_fins%d" % i] = Mesh()
        Z.fin(cols["col_fins%d" % i], spec, 0, sec=Z.SLAB if form in Z.TAILS else Z.SECTION)
    strung, wire_cols, ship.wire_log = Z.wires(H, wire_fouls(ship, hull_set, {**fit, **kit_fit}, logos))
    if wire_cols:
        fit["wires"] = strung
        cols.update(wire_cols)
    return hull_set, fit, logos, cols, marks, moves, kit_fit, kit_marks, placed


# Parts no shipped class places, kept baked so a class file can ask for them: a side turret's double ball in its drum.
KEPT = ("gun2_ball_drum_100",)


def kit(args):
    """Bakes every part the shipped classes place into models/zeppelin_parts.glb.bin, each piece a node <part>__<piece>
    and each mark <part>__<mark> about the part's foot, on one atlas the hull's compositor paints for its owner."""
    # The cargo hull is cargo_hull.py's, with turrets of its own; every class whose shape gives a beam is this generator's.
    names = sorted(os.path.splitext(f)[0] for f in os.listdir(CLASSES) if f.endswith(".json") and "beam" in json.load(open(os.path.join(CLASSES, f), encoding="utf-8-sig")).get("shape", {}))
    pids = sorted({pid for c in names for _, pid, *_ in build(Ship(c, *resolve(c)))[8]} | set(KEPT))
    B, mats, col_mat, logo_mat = Z.scene(args)
    meshes, cols, marks, apart = {}, {}, {}, {}
    for k, pid in enumerate(pids):
        pieces, points = kit_part(pid)
        # Apart for the bake, so no part shades another; back on its foot before the export.
        off = V((60.0 * k, 0.0, 0.0))
        for piece, m in pieces.items():
            node = "%s__%s" % (pid, piece)
            (cols if piece == "col" else meshes)[node] = K.moved(m, np.eye(3), off)
            apart[node] = off
        marks.update(("%s__%s" % (pid, n), tuple(float(v) for v in p)) for n, p in points.items())
    engines = {pid: pid.split("_")[1:] for pid in pids if pid.startswith("nacelle_")}
    trim = Z.trimmed(meshes, [pid + "__wreck" for pid in engines])
    obj = Z.objects(B, list(meshes.items()), {}, cols, mats, col_mat, logo_mat)
    everything = list(bpy.context.scene.objects)
    live = [obj[n] for n in meshes if not n.endswith("__wreck")]
    B.bake(Z.PARTS + "_fit", [live, [obj[n] for n in meshes if n.endswith("__wreck")]], args.fit_size, args.out, everything, Z.look)
    Z.soot(B, [(obj[pid + "__wreck"], apart[pid + "__wreck"], size, design) for pid, (design, size, _) in engines.items()], obj["swatches"], os.path.join(args.out, Z.PARTS + "_fit.jpg.bin"), everything, args.fit_size)
    # An engine's wreck keeps its paint where the fire left it.
    Z.bake_plate_mask(B, [obj[n] for n in meshes], {n: [k == FP for _, _, k in meshes[n].faces] for n in meshes}, os.path.join(args.out, Z.PARTS + "_fit_mask.jpg.bin"), everything)
    Z.lay_trim(B, obj, meshes, trim)
    from mathutils import Matrix
    for node, off in apart.items():
        obj[node].data.transform(Matrix.Translation((-off[0], off[2], -off[1])))
    for pid, (design, size, kind) in engines.items():
        for i, (piece, faces) in enumerate(Z.loose_parts(V((0.0, 0.0, 0.0)), kind == "seated", size, design)):
            Z.loosen(obj, "%s__loose%d" % (pid, i), obj["%s__%s" % (pid, piece)], faces)
    path = Z.export(obj, marks, args.out, Z.PARTS)
    print("ZEPPELIN %s: %d parts (%s), %d pieces; %s (%d bytes)" % (Z.PARTS, len(pids), ", ".join(pids), len(obj), path, os.path.getsize(path)))


_KIT = {}


def kit_part(pid):
    """A kit part's pieces and marks (walk_part, zeppelin_kit.part_pieces), drawn once a run."""
    if pid not in _KIT:
        _KIT[pid] = walk_part(pid) if pid.startswith("walk_") else Z.part_pieces(pid)
    return _KIT[pid]


def gun_reach(design, size, names=("guns", "cupola")):
    """How far a design's named pieces reach from its trunnions, as they traverse and elevate about them."""
    pieces, points = kit_part(Z.part_id(design, size))
    g = V(points["gun_at"])
    return max(np.linalg.norm(V(p) - g) for n in names for pts, _, _ in pieces[n].faces for p in pts)


def sweep(design, size):
    """How far from its foot a design's guns and cupola reach as they traverse and elevate about its trunnions."""
    return np.linalg.norm(V(kit_part(Z.part_id(design, size))[1]["gun_at"])) + gun_reach(design, size)


def bracket_reach(design, size):
    """How far a bracket's gangway runs on past the platform's middle under its ring (zeppelin_kit.BRACKET_DECK), or None
    for a design that stands on a platform."""
    return OUTRIGGER_SOCKET[0] + Z.BRACKET_DECK[3] * size if design.endswith("_bracket") else None


_CLEAR = {}


def clear_of(design):
    """A design's clear elevation (zeppelin_kit.clear_pitch), checked against its drawn base, found once a run."""
    if design not in _CLEAR:
        _CLEAR[design] = Z.clear_pitch(design)
        Z.check_clear(design, _CLEAR[design])
    return _CLEAR[design]


def write_mounts(path, placed):
    """The hull's mounts as the rigger places parts on them, one line a part a node takes: where each piece and mark lands,
    a turret's clear elevation, and each place the part stands at, its foot and its frame's rows in the game's frame."""
    mounts = {}
    for node, pid, frame, foot_at, design in placed:
        mounts.setdefault((node, pid), (design, []))[1].append([round(float(v), 4) for v in foot_at] + [round(float(v), 6) for v in np.ravel(frame)])
    lacking = {pid for _, pid in mounts} - kit_parts(os.path.join(os.path.dirname(path), Z.PARTS + ".glb.bin"))
    if lacking:
        print("ZEPPELIN %s: the part kit lacks %s, bake it (-Kit)" % (os.path.basename(path), ", ".join(sorted(lacking))))
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("[\n%s\n]\n" % ",\n".join(json.dumps({"node": node, "part": pid, "names": Z.piece_names(node, pid), "clear": clear_of(design) if design else None, "places": places})
                                          for (node, pid), (design, places) in mounts.items()))


def contents(path):
    """A model file's glTF document."""
    with open(path, "rb") as f:
        data = f.read()
    return json.loads(data[20:20 + int.from_bytes(data[12:16], "little")])


def kit_parts(path):
    """The part ids a baked part kit holds, none where it is not baked."""
    return {n["name"].split("__")[0] for n in contents(path)["nodes"]} if os.path.exists(path) else set()


def same_wires(path, strung):
    """Whether a baked model file's strafe wires span the box strung does, to a decimetre; strung is None for no wires."""
    doc = contents(path)
    baked = [doc["accessors"][p["attributes"]["POSITION"]] for n in doc["nodes"] if n["name"] == "wires" for p in doc["meshes"][n["mesh"]]["primitives"]]
    if not baked or strung is None:
        return not baked and strung is None
    pts = [p for f in strung.faces for p in f[0]]
    return np.allclose((np.min([b["min"] for b in baked], axis=0), np.max([b["max"] for b in baked], axis=0)), (np.min(pts, axis=0), np.max(pts, axis=0)), rtol=0.0, atol=0.1)


def wire_fouls(ship, hull_set, fit, logos):
    """What a strafe wire ring must stand clear of: the fins, each pod and its propeller, each turret's guns over their
    traverse, the gondolas, each crane and its swing, each hangar bay's launch, each battery's casemate and line of fire
    (the broadside's 45 degree cone), the gun pods and the logos. fit holds the placed kit parts (nacelles, propellers,
    turret guns) beside the hull's own."""
    out = [Z.foul_mesh("fins", hull_set["fins"], 3.0)]
    out += [Z.foul_mesh(n, fit[n], 3.0) for n in fit if n[1:4] == "eng" and not n.endswith("_wreck")]
    # A gun's barrels sweep round its pivot, so its bounds grow by their reach.
    out += [Z.foul_mesh(n, fit[n], 8.0) for n in fit if n.startswith(("gun", "flak_gun"))]
    out += [Z.foul_box("gondola%d" % i, (-x - 3.0, y0 - 3.0, z0 - 3.0), (x + 3.0, y1 + 3.0, z1 + 3.0))
            for i, (x, y0, y1, z0, z1) in enumerate(ship.gondola_box(g) for g in ship.shape["gondolas"])]
    for name, kind, flank, part, (px, py, pz) in ship.hooks():
        out.append(Z.foul_mesh(name, fit[name], 3.0))
        if kind == "side":
            # The jib swings 90 degrees aft into its car, and a plane runs in along the hook's line from astern.
            out.append(Z.foul_box(name + " swing", (min(0.0, px) - 5.0, py - 10.0, pz - 10.0), (max(0.0, px) + 5.0, py + 20.0, pz + 300.0)))
        elif kind == "trapeze":
            out.append(Z.foul_box(name + " approach", (-15.0, py - 10.0, pz - 20.0), (15.0, py + 15.0, pz + 300.0)))
    for node, _, fy, z, hx, _ in hangars(ship):
        out.append(Z.foul_box(node + " launch", (-hx - 10.0, fy - Z.BAY_DROP - 40.0, z - 40.0), (hx + 10.0, fy + 3.0, z + 60.0)))
    for _, _, side, guns in batteries(ship):
        for gun, _, _, _, muzzle, *_ in guns:
            # The gun's own stretch of casemate, as a battery's guns may stand a gas bag apart.
            out.append(Z.foul_box(gun, V(muzzle) - (12.0, 7.0, 8.0), V(muzzle) + (12.0, 7.0, 8.0)))
            out.append(Z.foul_cone(gun + " fire", muzzle, (side, 0.0, 0.0), 45.0))
    out += [Z.foul_box("gun pod %d" % i, V(at) - 8.0, V(at) + 8.0) for i, (at, _) in enumerate(gun_pods(ship))]
    out += [Z.foul_box("mast%d" % i, (-4.0, min(0.0, 1.5 * MASTS[mast["on"]] * ship.H.RY), ship.z(mast["at"]) - 18.0), (4.0, max(0.0, 1.5 * MASTS[mast["on"]] * ship.H.RY), ship.z(mast["at"]) + 16.0)) for i, mast in enumerate(ship.shape.get("masts", []))]
    out += [Z.foul_mesh(n, logos[n]) for n in ("logo_r", "logo_l")]
    return out


# ---- the masks

def paint_jobs(masks, kind):
    """A kind's paint jobs as (mask file suffix, mask): its one mask, or each of its list, the first under the kind's own
    suffix and each further one under <kind>_<name>."""
    listed = masks[kind] if isinstance(masks[kind], list) else [masks[kind]]
    return [(kind if i == 0 else "%s_%s" % (kind, m["name"]), m) for i, m in enumerate(listed)]


def blocks(area, rng):
    """A blocks area's rectangles as (colour, first and last station, lower and upper edge in degrees): each of its
    length and height, inside the area's stations and edges, in its two colours in turn."""
    (s0, s1), (lo, hi), b = area["stations"], (area.get("above", (-90.0, -90.0))[0], area.get("below", (90.0, 90.0))[0]), area["blocks"]
    out = []
    for i in range(b["count"]):
        n, h = rng.uniform(*b["length"]), rng.uniform(*b["height"])
        s, a = rng.uniform(s0, s1 - n), rng.uniform(lo, hi - h)
        out.append((b["colours"][i % 2], s, s + n, a, a + h))
    return out


def layout(spec, L, seed):
    """A mask's colour (0 to 3) for each canvas texel: base, then each area in turn over it, then gallery on a gallery's
    body where the spec names one, then fins on the fins with each of fin_areas in turn over it, and fin_edge, where named,
    on their leading edges. A fin area spans stations along the hull and reach outward, shares from the axis to the tip. An area
    spans stations along the hull and, between its above and below edges, degrees above the waist; each edge runs straight from its value at the area's first station to its
    value at the last. A blocks area draws its seeded rectangles instead (blocks), its edges taken at its first station."""

    def fn(z, a, th, fin, car=None):
        s = (z + L) / (2 * L)
        out = np.full(z.shape, spec["base"])
        for i, area in enumerate(spec["areas"]):
            if "blocks" in area:
                for c, r0, r1, e0, e1 in blocks(area, Z.seeded(seed, "blocks%d" % i)):
                    out = np.where((s >= r0) & (s < r1) & (a >= e0) & (a < e1), c, out)
                continue
            s0, s1 = area["stations"]
            (a0, a1), (b0, b1) = area.get("above", (-90.0, -90.0)), area.get("below", (90.0, 90.0))
            u = np.clip((s - s0) / (s1 - s0), 0.0, 1.0)
            inside = (s >= s0) & (s < s1) & (a >= a0 + (a1 - a0) * u) & (a < b0 + (b1 - b0) * u)
            out = np.where(inside, area["colour"], out)
        if car is not None and "gallery" in spec:
            out = np.where(car, spec["gallery"], out)
        tail = np.full(z.shape, spec["fins"])
        for area in spec.get("fin_areas", []):
            (s0, s1), (r0, r1) = area.get("stations", (-9.0, 9.0)), area.get("reach", (0.0, 1.0))
            tail = np.where((s >= s0) & (s < s1) & (fin % 1.0 >= r0) & (fin % 1.0 < r1), area["colour"], tail)
        return np.where(fin, np.where((fin >= 2) & ("fin_edge" in spec), spec.get("fin_edge", 0), tail), out)
    return fn


def paint(ship, out):
    """The class's canvas lines and paint masks, drawn off its model file in out (Z.paint)."""
    name, shape = ship.name, ship.shape
    H, prof = ship.H, ship.prof

    spans = [(ship.z(g["from"]), ship.z(g["to"]), g["width"] / 2 + 0.5) for g in shape["gondolas"] if "decks" in g]

    def is_car(x, y, z):
        """A gallery's body, under the envelope's underside within its width and length."""
        k = np.maximum(prof(z), 1e-6)
        under = -H.RY * k * np.sqrt(np.clip(1 - (x / (H.RX * k)) ** 2, 0.0, 1.0))
        return (y < under - 0.3) & np.any([(z >= z0) & (z <= z1) & (np.abs(x) < w) for z0, z1, w in spans], axis=0)

    def is_fin(x, y, z):
        """1 on a fin, 2 on its leading edge, else 0, and on both the share of its reach outward added. A fin stands clear of
        the envelope's own radius, aft, off any gallery."""
        fin = (z > 0.5 * H.L) & (np.sqrt((x / H.RX) ** 2 + (y / H.RY) ** 2) > prof(z) * 1.04 + 0.02)
        if spans:
            fin = fin & ~is_car(x, y, z)
        edge, share = np.zeros(fin.shape, bool), np.zeros(fin.shape)
        for o, d, p, st in Z.fin_specs(shape["fins"], ship.sz, ship.sr):
            out, off = ((x - o[0]) * v[0] + (y - o[1]) * v[1] for v in (d, p))
            here = (np.abs(off) < st[0][3]) & (out > 0)
            edge |= here & (Z.edge_distance(out, z, st) < FIN_EDGE)
            share = np.where(here, np.clip(out / st[-1][0], 0.0, 0.999), share)
        return np.where(fin, np.where(edge, 2, 1) + share, 0.0)

    layouts = {suffix: layout(spec, H.L, "%s %s" % (name, suffix)) for kind in KINDS for suffix, spec in paint_jobs(shape["masks"], kind)}
    Z.paint(H, name, out, layouts, is_fin, [ship.engine_at(s, n) for s in (-1, 1) for n in range(len(ship.pods()))], is_car=is_car if spans else None)


def main():
    p = Z.arg_parser()
    p.add_argument("--kit", action="store_true", help="bake the part kit every shipped class places, models/%s.glb.bin, in place of a class" % Z.PARTS)
    p.add_argument("--class", dest="cls", help="the class file's name, chicago for zeppelins/chicago.json, or the "
                   "path of a class file elsewhere, for a look; that model goes to .scratch/zeppelin_scratch/")
    p.add_argument("--mounts-only", action="store_true", help="write the class's mounts file alone, where only its placed parts change; refused where the strafe wires move with them")
    p.add_argument("--fins", help="another fin form, for a look; the model goes to .scratch/zeppelin_fins/")
    p.add_argument("--flak", action="store_true", help="every turret a flak turret, for a look; the model goes to .scratch/zeppelin_flak/")
    args = p.parse_args(Z.argv())
    if args.kit:
        kit(args)
        return
    if not args.cls:
        p.error("--class or --kit is required")
    resolved, shape = resolve(args.cls)
    scratch = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(Z.HERE))), ".scratch")
    if args.cls.endswith(".json"):
        args.out = os.path.join(scratch, "zeppelin_scratch")
    if args.flak:
        resolved["turrets"] = [{"kind": "flak", "place": t["place"]} for t in resolved["turrets"]]
        args.out = os.path.join(scratch, "zeppelin_flak")
    if args.fins:
        if args.fins not in Z.FORMS:
            raise SystemExit("--fins: unknown fin form %r (one of %s)" % (args.fins, ", ".join(Z.FORMS)))
        shape = dict(shape, fins=args.fins)
        args.out = os.path.join(scratch, "zeppelin_fins")
    name = os.path.splitext(os.path.basename(args.cls))[0]
    ship = Ship(name, resolved, shape)
    if args.mounts_only:
        _, fit, *_, mounted = build(ship)
        if not same_wires(os.path.join(args.out, name + ".glb.bin"), fit.get("wires")):
            raise SystemExit("%s: the strafe wires move clear of its parts, and they are the hull's own: bake the class" % name)
        write_mounts(os.path.join(args.out, name + "_mounts.json.bin"), mounted)
        print("ZEPPELIN %s: mounts written" % name)
        return
    if args.paint_only:
        paint(ship, args.out)
        print("ZEPPELIN %s: lines and masks drawn" % name)
        return
    B, mats, col_mat, logo_mat = Z.scene(args)
    hull_set, fit, logos, cols, marks, moves, kit_fit, kit_marks, mounted = build(ship)
    obj = Z.objects(B, list(hull_set.items()) + list(fit.items()) + list(kit_fit.items()), logos, cols, mats, col_mat, logo_mat)
    everything = list(bpy.context.scene.objects)

    sections = len(ship.H.sect) - 1
    envelopes = [obj["envelope%d" % i] for i in range(sections)]
    Z.smooth(envelopes + [obj["fins"]])
    Z.weld(obj["near0"])
    frames = [obj["frame%d" % i] for i in range(sections)]
    stand = [obj["mid"], obj["far"]]
    canvas_faces = {n: [k in (CV, TP) for _, _, k in hull_set[n].faces] for n in hull_set}
    Z.bake_hull(B, name, [envelopes + [obj["fins"]]], stand, [obj["near0"]] + [obj[n] for n in hull_set if "_door_" in n], frames, canvas_faces, args, everything)
    live = [obj[n] for n in fit if not n.endswith("_wreck") and not n.startswith("debris")]
    wrecks = [obj[n] for n in fit if n.endswith("_wreck")]
    loose = [obj[n] for n in fit if n.startswith("debris")]
    # A class with no hangar bay has no wreck of its own, and an empty group cannot bake.
    B.bake(name + "_fit", [group for group in (live, wrecks, loose) if group], args.fit_size, args.out, everything, Z.look)
    Z.bake_plate_mask(B, live, {n: [k == FP for _, _, k in fit[n].faces] for n in fit}, os.path.join(args.out, name + "_fit_mask.jpg.bin"), everything)
    if args.render and kit_fit:
        # The placed parts take a look of their own for the review alone: the game draws them from the kit's atlas.
        look = os.path.join(args.render, "_parts_look")
        os.makedirs(look, exist_ok=True)
        B.bake(name + "_parts_look", [[obj[n] for n in kit_fit if not n.endswith("_wreck")], [obj[n] for n in kit_fit if n.endswith("_wreck")]],
               1024, look, everything, Z.look)

    for move in moves:
        move(obj)
    # The moving parts take their hinges once every bake has read them where they stand.
    placed = batteries(ship)
    for _, action, side, guns in placed:
        for gun, _, _, _, muzzle, hinge_at, _ in guns:
            Z.battery_motion(action, side, obj[gun], obj["col_" + gun], obj[gun + "_door"], muzzle, hinge_at)
    path = Z.export({n: o for n, o in obj.items() if n not in kit_fit}, marks, args.out, name)
    write_mounts(os.path.join(args.out, name + "_mounts.json.bin"), mounted)
    paint(ship, args.out)
    count = {n: m.triangles() for n, m in list(hull_set.items()) + list(fit.items())}
    group = lambda pre: sum(v for k, v in count.items() if k.startswith(pre))
    engines = sum(m.triangles() for n, m in kit_fit.items() if n[1:4] == "eng" and not n.endswith("_wreck"))
    print("ZEPPELIN %s: %.1f m, %d sections, %d pods, fins %s; near0 %d, fins %d, envelope %d, frame %d, engines %d (wrecks %d), "
          "mid %d, far %d, debris %d (%d pieces), collision %d hull(s); atlases %d and %d; %s (%d bytes)" % (
              name, 2 * ship.H.L, sections, 2 * len(ship.pods()), shape["fins"], count["near0"], count["fins"], group("envelope"),
              group("frame"), engines, sum(m.triangles() for n, m in kit_fit.items() if n[1:4] == "eng" and n.endswith("_wreck")), count["mid"], count["far"],
              group("debris"), len(loose), len(cols), args.hull_size, args.fit_size, path, os.path.getsize(path)))
    print("ZEPPELIN %s turrets: %s" % (name, ", ".join("%sturret%d %s %s x%d" % (p, i, t["place"], t["kind"], t.get("barrels", 1)) for p, i, t, *_ in mounts(ship)) or "none"))
    print("ZEPPELIN %s batteries: %s" % (name, ", ".join("%s (%s) %s" % (node, action, " ".join(g[0] for g in guns)) for node, action, _, guns in placed) or "none"))
    for line in ship.wire_log:
        print("ZEPPELIN %s wire ring: %s" % (name, line))
    print("ZEPPELIN %s hangar bays: %s" % (name, ", ".join("%s (%s) floor %.1f, z %.1f" % (node, action, fy, z) for node, action, fy, z, *_ in hangars(ship)) or "none"))
    if args.render:
        render(obj, ship, os.path.join(args.render, name + ("_" + args.fins if args.fins else "") + ("_flak" if args.flak else "")), args.out, sections, kit_marks, mounted)


# Three flat test colours for the mask cells (sRGB), so each mask's three channels read apart.
TEST = ((200, 40, 40), (40, 160, 60), (40, 70, 200))


def turret_pose(obj, marks, prefix, i, R, clear, w, turn=None):
    """Turns turret i, its site's frame R, to look along w as far as its arc's clear elevation lets it, as TurretController
    does in the site's frame, or to turn's (traverse, elevation) in radians; returns each moved object with its world
    matrix before."""
    from mathutils import Matrix, Vector

    if turn is None:
        lx, ly, lz = R.T @ V(w)
        pitch = max(math.asin(max(-1.0, min(1.0, ly))), math.radians(clear))
        yaw = math.atan2(-lx, -lz) if abs(ly) < 0.999 else 0.0
    else:
        yaw, pitch = turn
    ry = np.array(Matrix.Rotation(yaw, 3, "Y"))
    rx = np.array(Matrix.Rotation(pitch, 3, "X"))
    P = np.array(((1.0, 0.0, 0.0), (0.0, 0.0, -1.0), (0.0, 1.0, 0.0)))   # the game's frame into Blender's
    out = []
    for name, turn, pivot in (("%sturret%d" % (prefix, i), ry, "%sturret%d_at" % (prefix, i)), ("%sgun%d" % (prefix, i), ry @ rx, "%sgun%d_at" % (prefix, i))):
        o, p = obj[name], Vector(P @ V(marks[pivot]))
        out.append((o, o.matrix_world.copy()))
        o.matrix_world = Matrix.Translation(p) @ Matrix(P @ R @ turn @ R.T @ P.T).to_4x4() @ Matrix.Translation(-p) @ o.matrix_world
    return out


def ball_cone(c, axis, clear, length=9.0):
    """A red cone from the ball's middle c back along its socket's axis, the reach its arc leaves out, for the review."""
    d, n = -V(axis) / np.linalg.norm(axis), 24
    u = np.cross(d, (0.0, 1.0, 0.0) if abs(d[1]) < 0.9 else (1.0, 0.0, 0.0))
    u /= np.linalg.norm(u)
    v, r = np.cross(d, u), length * math.tan(math.radians(90.0 + clear))
    pts = [V(c)] + [V(c) + d * length + r * (math.cos(2 * math.pi * k / n) * u + math.sin(2 * math.pi * k / n) * v) for k in range(n)]
    mesh = bpy.data.meshes.new("ball_cone")
    mesh.from_pydata([(p[0], -p[2], p[1]) for p in pts], [], [(0, 1 + k, 1 + (k + 1) % n) for k in range(n)] + [tuple(range(n, 0, -1))])
    mat = bpy.data.materials.new("ball_cone")
    mat.use_nodes = True
    bsdf = next(x for x in mat.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.9, 0.1, 0.1, 1.0)
    bsdf.inputs["Alpha"].default_value = 0.45
    mesh.materials.append(mat)
    o = bpy.data.objects.new("ball_cone", mesh)
    bpy.context.scene.collection.objects.link(o)
    return o


def render(obj, ship, out, model_dir, sections, marks, placed):
    """Review cells: the hull from four sides, each turret place, each hook deployed and stowed, each bay door and
    hangar bay shut and open, and each owner kind's mask tinted in the test colours."""
    show, aim, shot = Z.review(obj, out)
    D = 4.6 * ship.H.L
    body = ["near0", "fins"] + ["envelope%d" % i for i in range(sections)] + [n for n in obj if n[1:4] == "eng" and not n.endswith("_wreck")]
    body += [n for n in obj if n.startswith(("turret", "gun", "flak_", "crane_", "bay_door")) and not n.endswith("_wreck")]
    body += [n for n in obj if n.startswith(("turret", "gun", "flak_")) and not n.endswith("_wreck")]
    body += [n for n in obj if n[1:].startswith(("battery", "broad"))]
    body += [n for n in obj if n.startswith("hangar") and not n.endswith("_wreck")]
    body += [n for n in ("wires",) if n in obj]
    show(body + ["logo_r", "logo_l", "logo_fin_r", "logo_fin_l"])
    views = (("hull__broadside", (1, 0.06, 0)), ("hull__bow_quarter", (0.8, 0.3, -1)), ("hull__stern_quarter", (0.8, 0.3, 1)),
             ("hull__below", (0.35, -1, 0.25)))
    for stem, d in views:
        aim((0, -10, 0), d, D)
        shot(stem)
    aim((0, 0, 0.92 * ship.H.L), (0.75, 0.3, 0.6), 9.0 * ship.H.RY)
    shot("hull__tail")
    for g in [g for g in ship.shape["gondolas"] if "decks" in g]:
        x, y0, y1, _, _ = ship.gondola_box(g)
        a, b = g["decks"][0]
        aim((x, (y0 + y1) / 2, ship.z((a + b) / 2)), (1.0, -0.12, -0.45), 140)
        shot("gallery__deck")
        z0, z1 = ship.z(g["from"]), ship.z(g["to"])
        for stem, z, d, dist in (("bow", z0 + 20.0, (0.55, -0.15, -1.0), 110), ("front", z0 + 30.0, (1.0, -0.25, -0.35), 150),
                                 ("back", z1 - 30.0, (1.0, -0.25, 0.4), 150)):
            aim((0.0, (y0 + y1) / 2, z), d, dist)
            shot("gallery__" + stem)
    aim((0, 0, 0.91 * ship.H.L), (1.0, 0.0, 0.05), 6.2 * ship.H.RY)
    shot("fins__side")
    aim((0, -5, 0.96 * ship.H.L), (0.05, 0.15, 1.0), 9.0 * ship.H.RY)
    shot("fins__astern")
    # The starboard engines and what they carry, three quarters from below and from above.
    pods = [ship.engine_at(1, n) for n in range(len(ship.pods()))]
    if pods:
        mid, span = np.mean(pods, axis=0), max(p[2] for p in pods) - min(p[2] for p in pods)
        for stem, d in (("below", (1.0, -0.6, -0.7)), ("above", (1.0, 0.6, -0.7))):
            aim(tuple(mid), d, 0.8 * span + 60.0)
            shot("engines__" + stem)
    # The first turret of each place, close, from outboard and ahead of where it looks.
    shown = set()
    for prefix, i, t, at, ventral, aft, _ in mounts(ship):
        if t["place"] not in shown:
            shown.add(t["place"])
            aim(tuple(at), (1.0 if at[0] >= 0 else -1.0, -0.4 if ventral else 0.45, 0.6 if aft else -0.6), 32)
            shot("turret__" + t["place"])
            _, _, frame, _, design = next(p for p in placed if p[0] == "%sturret%d" % (prefix, i))
            c, clear = marks["%sgun%d_at" % (prefix, i)], clear_of(design)
            view = {"engine": (math.copysign(1.0, c[0]), 0.35, -0.5), "tail": (1.0, 0.25, 0.5)}.get(t["place"], (math.copysign(0.5, c[0]), 0.3, -1.0))
            if t.get("mount") == "ball":
                aim(tuple(at), (1.0 if at[0] >= 0 else -1.0, -0.15, 0.6 if aft else -0.3), 60)
                shot("turret__%s_ball_far" % t["place"])
                # The ball itself, close, at rest and turned straight up, down, ahead and aft, then the cone it cannot reach.
                aim(c, view, 18)
                shot("turret__%s_ball_near" % t["place"])
                for stem, w in (("up", (0, 1, 0)), ("down", (0, -1, 0)), ("ahead", (0, 0, -1)), ("aft", (0, 0, 1))):
                    turned = turret_pose(obj, marks, prefix, i, frame, clear, w)
                    shot("turret__%s_ball_%s" % (t["place"], stem))
                    for o, m in turned:
                        o.matrix_world = m
                cone = ball_cone(c, frame[:, 1], clear)
                shot("turret__%s_ball_cone" % t["place"])
                bpy.data.objects.remove(cone)
            # Its guns at the edge of its arc, the lowest they swing clear of their base, at four traverses.
            aim(c, view, 14 if t["place"] == "engine" else 18)
            for yaw in (0, 90, 180, 270):
                turned = turret_pose(obj, marks, prefix, i, frame, clear, None, (math.radians(yaw), math.radians(clear)))
                shot("turret__%s_edge_%03d" % (t["place"], yaw))
                for o, m in turned:
                    o.matrix_world = m
            if t["place"] in ("tail", "engine", "outrigger", "pod"):
                aim(tuple(at), (1.0 if at[0] >= 0 else -1.0, 0.08, 0.0), 30)
                shot("turret__%s_side" % t["place"])
            if aft:
                aim(tuple(at), (0.3, 0.25, 1.0), 40)
                shot("turret__tail_astern")
    # Each plain car's front, from ahead and from the starboard bow, and its length from the side.
    for i, g in enumerate([g for g in ship.shape["gondolas"] if "decks" not in g]):
        x, y0, y1, z0, z1 = ship.gondola_box(g)
        dist = 4.0 * (2 * x + y1 - y0)
        for stem, d in (("ahead", (0.05, -0.08, -1.0)), ("quarter", (0.8, -0.25, -0.75))):
            aim((0.0, (y0 + y1) / 2, z0), d, dist)
            shot("car__%d_%s" % (i, stem))
        aim((0.0, (y0 + y1) / 2, (z0 + z1) / 2), (1.0, -0.12, 0.0), max(dist, 2.0 * (z1 - z0)))
        shot("car__%d_side" % i)
    for name, kind, flank, (_, _, pivot, _, _), point in ship.hooks():
        leaves = [(name + leaf, ship.door_leaves[name + leaf][2]) for leaf in DOOR_LEAVES if name + leaf in ship.door_leaves]
        # A trapeze through a bay door or a hangar bay opens those leaves in its own action, so it is posed with them open.
        hook = next(h for n, _, h in ship.named_hooks() if n == name)
        if ship.in_doors(hook) is not None:
            leaves += [("bay_door%d_l" % ship.in_doors(hook), -1), ("bay_door%d_r" % ship.in_doors(hook), 1)]
        elif ship.in_bay(hook):
            node = ship.in_bay(hook)[0]
            leaves += [(node + leaf, ship.door_leaves[node + leaf][2]) for leaf in DOOR_LEAVES if node + leaf in ship.door_leaves]
            leaves += [(leaf, side) for leaf, side in ((node + "_door_l", -1), (node + "_door_r", 1)) if leaf in obj]
        for leaf, side in leaves:
            obj[leaf].rotation_euler = (0.0, math.radians(-Z.DOOR_SWING[1] * side), 0.0)
        aim(tuple((np.array(pivot) + np.array(point)) / 2), (flank * 1.0, -0.2, 0.9), 170)
        shot("hook__%s_deployed" % name)
        if leaves:
            # The trapeze's door from beside the floor; a side crane's from outboard, along its wall.
            near = (0.0, pivot[1] - 14.0, pivot[2] + 11.0) if kind != "side" else (pivot[0], pivot[1], pivot[2] + 30.0)
            aim(near, (1.0, -0.15, 0.1) if kind != "side" else (flank * 1.0, -0.3, 0.45), 80)
            shot("hook__%s_door_open" % name)
        lift = "lift" if ship.lifts(hook) else kind
        Z.stow(obj, name, lift, flank)
        for leaf, _ in leaves:
            obj[leaf].rotation_euler = (0.0, 0.0, 0.0)
        if leaves:
            shot("hook__%s_door_shut" % name)
            aim(tuple((np.array(pivot) + np.array(point)) / 2), (flank * 1.0, -0.2, 0.9), 170)
        shot("hook__%s_stowed" % name)
        Z.stow(obj, name, lift, flank, stowed=False)
    for i, station in enumerate(ship.shape.get("bay_doors", [])):
        gx, gy0 = ship.gallery(station, "")[:2]
        aim((0.0, gy0, ship.z(station)), (0.6, -1.0, 0.5), 70)
        shot("doors__%d_shut" % i)
        for leaf, side in (("bay_door%d_l" % i, -1), ("bay_door%d_r" % i, 1)):
            obj[leaf].rotation_euler = (0.0, math.radians(-80.0 * side), 0.0)
        shot("doors__%d_open" % i)
        aim((0.0, gy0, ship.z(station)), (0.03, -1.0, 0.05), 40)
        shot("doors__%d_up" % i)
        for leaf in ("bay_door%d_l" % i, "bay_door%d_r" % i):
            obj[leaf].rotation_euler = (0.0, 0.0, 0.0)
    for node, _, fy, z, *_ in hangars(ship):
        aim((0.0, fy - Z.BAY[2], z), (0.7, -0.8, 0.5), 75)
        shot("hangar__%s_shut" % node)
        for leaf, side in ((node + "_door_l", -1), (node + "_door_r", 1)):
            obj[leaf].rotation_euler = (0.0, math.radians(-Z.BAY_OPEN[1] * side), 0.0)
        shot("hangar__%s_open" % node)
        aim((0.0, fy, z), (0.03, -1.0, 0.05), 45)
        shot("hangar__%s_up" % node)
        for leaf in (node + "_door_l", node + "_door_r"):
            obj[leaf].rotation_euler = (0.0, 0.0, 0.0)
    # The first starboard battery, close, stowed and then posed at its deploy's end.
    for _, action, side, guns in [b for b in batteries(ship) if b[2] > 0][:1]:
        aim(guns[len(guns) // 2][4], (1.0, 0.3, -0.45), 26.0 * len(guns))
        shot("battery__stowed")
        scene = bpy.context.scene
        tracks = [t for o in obj.values() if o.animation_data for t in o.animation_data.nla_tracks if t.name == action]
        for t in tracks:
            t.mute = False
        scene.frame_set(int(Z.DEPLOY[1][1] * scene.render.fps / scene.render.fps_base) + 1)
        shot("battery__deployed")
        for t in tracks:
            t.mute = True
        scene.frame_set(0)
    # The first engine whole and then as its wreck, from outboard below.
    wreck = next((n for n in obj if re.match(r"^[lr]eng\d+_wreck$", n)), None)
    if wreck:
        whole = wreck[:-len("_wreck")]
        side = 1 if whole[0] == "r" else -1
        at = tuple(ship.engine_at(side, int(whole[4:]) - 1))
        aim(at, (side * 1.0, -0.3, -0.5), 34)
        shot("engine__whole")
        aim(at, (side * 0.35, -0.1, 1.0), 30)
        shot("engine__whole_aft")
        show([n for n in body if n not in (whole, whole + "_prop", whole + "_shell")] + [wreck, whole + "_shell_wreck"])
        shot("engine__wreck_aft")
        aim(at, (side * 1.0, -0.3, -0.5), 34)
        shot("engine__wreck")
        show(body)
    show([n for n in body if n != "envelope1"] + ["frame1"])
    aim((0, 0, 0), (1, 0.2, 0.35), 0.6 * D)
    shot("hull__section_burnt")
    show(body)
    for kind in [suffix for k in KINDS for suffix, _ in paint_jobs(ship.shape["masks"], k)]:
        untint = Z.tint(obj, "envelope0", os.path.join(model_dir, "%s_mask_%s.jpg.bin" % (ship.name, kind)), TEST)
        aim((0, -10, 0), (0.85, 0.2, 0.45), D)
        shot("mask__" + kind)
        aim((0, -10, 0), (-0.85, -0.25, -0.45), D)
        shot("mask__%s_port_below" % kind)
        untint()


if __name__ == "__main__":
    main()
