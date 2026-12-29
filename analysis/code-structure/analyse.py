#!/usr/bin/env python3
"""Evaluates what Program.cs extracted. Usage and results: FINDINGS.md.

    analyse.py cycles                 the type cycles, largest first
    analyse.py upward                 references against the order, by namespace pair and by type
    analyse.py upward --search Flight every order of one family, the ones with the fewest first
    analyse.py clusters <Type>        members that share state, and what they share with the rest
    analyse.py users <Type>           who uses which members of one type
    analyse.py parts                  the five parts of Mech3 and the references between them
"""

import collections
import itertools
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[2]
DATA = REPO / ".scratch" / "code-structure"

TEST = (REPO / "CSVM.Tests" / "FamilyOrderTests.cs").read_text(encoding="utf-8-sig")

# What a searched order must keep, lower first: the camera reads the airframe alone, the lab and the
# custom plane are read by nobody beside them, and the hangar's tables read the shared menu.
HELD = {
    "Flight": [("Airframe", "Camera")] + [(n, "Hangar") for n in ("Weapons", "Modes", "Airframe", "Camera", "Audio", "Ai", "Hud", "Rigs")],
    "UI": [("Menu", "Hangar")] + [(n, "Labs") for n in ("Menu", "Hangar", "Campaign", "Paint", "Screens", "Menu.Original", "Overlays")],
}

# Mech3's five parts, lowest first, by the first pattern a type's name matches. Unmatched is Scene.
PARTS = ["Files", "Paint", "Generated", "Scene", "Anim"]
PART_NAMES = [
    ("Anim", r"AnimRuntime|AnimInstance|SequenceRunner|ISequenceHost|EventDispatch|LateStart|ModelAnimations|DestructibleRegistry"
             r"|EffectCycles|HookApproach|LandingApproach|ApproachShape|ScriptedPath|NodeFrame|MissionCutscenes"),
    ("Paint", r"Paint|SurfacePaint|ReceivedPaint|PlanePainter|ModTint|MilitiaPaint|DecalPixels|ShippedPaintCheck|SkippedPaintJob|ArtImage"
              r"|SkinSurfaces|PlaneSurfaces|SurfaceCopies|AirframeLivery"),
    ("Generated", r"Generated|Biome|Canopy|City|ClumpTile|CloudPuffs|CoastProfile|CoverPick|CoverTriangle|ForestCover|GroundCover"
                  r"|GroundLayer|Vegetation|RailRoute|ParallelRidges|RockFace|TerrainCarve|TileSolver|WorldMerge|SetPieceKit"
                  r"|PatternLibrary|TakenGround|SeamTiles|HangarFootprints|Corner|HorizonZone"),
    ("Files", r"GameZ|AnimZbd|AnimArchive|AnimBytes|AnimData|AnimDef|AnimEvent|AnimProgram|AnimSequence|AnimNodePrereq|TextureArchive"
              r"|TextureZbd|TextureImage|TexturePack|TextureDropIn|TextureSet|TexturePick|Sound|Zrdr|PngImage|TgaImage|Wav|SavedGrid"
              r"|Interp|Messages|UiStrings|Si[A-Z]|JsonConvert|GamePath|VehicleDefs|AiNet|AiVolume|AiSkill|AiRating|AiWeapon|Zeppelin"
              r"|Maneuver|MissionSetup|InstantAction|Enemy|Militia|CampaignMission|CampaignSequence|Airframe|ArmorGrade|DecodeCache"
              r"|ArchiveIntent|SessionArchives|RosterMarkers|Pickup|FogVolumeSpec|Destructible|ModAirframes|CombatVoice"
              r"|ClutterTemplateSpec|PufferState|WorldPartitionGrid|EnhancedSoundBlocks"),
]


# Members that only run the others in order, so they tie every cluster to every other.
LOOPS = {"_Ready", "_Process", "_PhysicsProcess", "_ExitTree", "SimStep", "Tick", "Build", "Dispatch", "Teardown",
         "BuildFlightRigs", "StartSession", "BuildWorldStage"}


def rows(name):
    path = DATA / name
    if not path.exists():
        sys.exit(f"{path} is missing: run the extractor first (FINDINGS.md).")
    return [line.split("\t") for line in path.read_text(encoding="utf-8").splitlines()]


TYPES = {r[0]: (r[1], int(r[2])) for r in rows("types.tsv")}
DEPS = [(a, b) for a, b, *_ in rows("deps.tsv") if a in TYPES and b in TYPES]


def namespace(type_name):
    return TYPES[type_name][0]


def short(type_name):
    """The bare name: no namespace, and no namespaces inside a generic argument list either."""
    return re.sub(r"[\w.]+\.", "", type_name)


def named(name):
    hits = [t for t in TYPES if t == name or short(t) == name]
    if len(hits) != 1:
        sys.exit(f"{name}: {len(hits)} types carry that name {hits}")
    return hits[0]


def families():
    return sorted(((p, int(r)) for p, r in re.findall(r'\("(CSVM[\w.]*)", (\d+)\)', TEST)), key=lambda f: -len(f[0]))


def orders():
    """The order of the namespaces in each family that has several, lowest first, by the family's name."""
    table = re.search(r"string\[\]\[\] Inside =\s*\{(.*?)\n    \};", TEST, re.S)[1]
    found = {}
    for row in re.findall(r"new\[\]\s*\{(.*?)\}", table, re.S):
        names = re.findall(r'"CSVM\.([\w.]+)"', row)
        family = names[0].split(".")[0]
        found[family] = [n.removeprefix(family).lstrip(".") for n in names]
    return found


INSIDE = orders()


def under(ns, prefix):
    return ns == prefix or ns.startswith(prefix + ".")


def rank(ns, table):
    """(family, place inside it); the place is None where the order does not name the namespace."""
    prefix, family = next(f for f in table if under(ns, f[0]))
    inside = INSIDE.get(prefix.removeprefix("CSVM."), [])
    rest = ns.removeprefix(prefix).lstrip(".")
    return family, inside.index(rest) if rest in inside else None


def upward_pairs():
    table = families()
    for a, b in DEPS:
        (fa, ia), (fb, ib) = rank(namespace(a), table), rank(namespace(b), table)
        if fb > fa or (fa == fb and ia is not None and ib is not None and ib > ia):
            yield a, b


def upward(argv):
    if argv[:1] == ["--search"]:
        return search(argv[1])
    pairs = sorted(upward_pairs())
    crossing = sum(namespace(a) != namespace(b) for a, b in DEPS)
    print(f"{len(pairs)} of {crossing} references between namespaces point upward")
    groups = collections.defaultdict(list)
    for a, b in pairs:
        groups[namespace(a), namespace(b)].append(f"{short(a)}>{short(b)}")
    for (a, b), names in sorted(groups.items(), key=lambda g: -len(g[1])):
        print(f"{len(names):4} {a} to {b}: {', '.join(names)}")
    for label, end in (("from", 0), ("to", 1)):
        print(label, collections.Counter(short(p[end]) for p in pairs).most_common(12))


def search(family):
    names = INSIDE[family]
    full = {("CSVM." + family + ("." + n if n else "")): n for n in names}
    weight = collections.Counter((full[namespace(a)], full[namespace(b)]) for a, b in DEPS
                                 if namespace(a) in full and namespace(b) in full and namespace(a) != namespace(b))
    found = []
    for order in itertools.permutations(names):
        place = {n: i for i, n in enumerate(order)}
        if all(place[low] < place[high] for low, high in HELD.get(family, [])):
            found.append((sum(w for (a, b), w in weight.items() if place[b] > place[a]), order))
    for count, order in sorted(found)[:5]:
        print(count, " < ".join(n or family for n in order))


def components(graph):
    """Tarjan's strongly connected components, iterative because the call depth is the graph's."""
    index, low, stack, on, out = {}, {}, [], set(), []
    for root in graph:
        if root in index:
            continue
        work = [(root, iter(graph[root]))]
        index[root] = low[root] = len(index)
        stack.append(root)
        on.add(root)
        while work:
            node, edges = work[-1]
            for other in edges:
                if other not in index:
                    index[other] = low[other] = len(index)
                    stack.append(other)
                    on.add(other)
                    work.append((other, iter(graph.get(other, ()))))
                    break
                if other in on:
                    low[node] = min(low[node], index[other])
            else:
                work.pop()
                if work:
                    low[work[-1][0]] = min(low[work[-1][0]], low[node])
                if low[node] == index[node]:
                    part = []
                    while not part or part[-1] != node:
                        part.append(stack.pop())
                        on.discard(part[-1])
                    out.append(part)
    return sorted((c for c in out if len(c) > 1), key=len, reverse=True)


def cycles(_):
    graph = collections.defaultdict(set)
    for a, b in DEPS:
        graph[a].add(b)
    found = components(graph)
    print(f"{len(found)} cycles, sizes {[len(c) for c in found]}")
    for part in (c for c in found if len(c) >= 5):
        inside = collections.Counter(b for a in part for b in graph[a] if b in part)
        hub = inside.most_common(1)[0][0]
        without = components({a: graph[a] - {hub} for a in part if a != hub})
        left = [len(c) for c in without if set(c) <= set(part)][:2]
        print(f"\n{len(part)}: most referenced {[(short(t), n) for t, n in inside.most_common(8)]}; without {short(hub)} {left}")
        print("  " + ", ".join(sorted(short(t) for t in part)))


def clusters(argv):
    try:
        import networkx
        from networkx.algorithms.community import greedy_modularity_communities
    except ImportError:
        sys.exit("clusters needs networkx: pip install networkx")
    name = named(argv[0])
    found = [(m, int(n), set(filter(None, s.split(","))), set(filter(None, c.split(",")))) for t, m, n, _, s, c in rows("members.tsv") if t == name]
    if not found:
        sys.exit(f"{name} is under 1,000 lines, so its members were not extracted.")
    read = collections.Counter(f for m in found for f in m[2])
    # State that a large share of the members reads belongs to no cluster, and neither does a build or step sequence.
    hubs = {f for f, n in read.items() if n > max(6, len(found) * 0.12)}
    graph = networkx.Graph()
    for member, lines, state, calls in found:
        if member == ".ctor" or lines > 170 or member in LOOPS:
            continue
        graph.add_edges_from((("m", member), ("f", f)) for f in sorted(state - hubs))
        graph.add_edges_from(((("m", member), ("m", c)) for c in sorted(calls - LOOPS)), weight=0.5)
    print(f"{name}: {len(found)} members, {len(read)} fields and properties, read everywhere: {', '.join(sorted(hubs))}")
    groups = []
    for group in greedy_modularity_communities(graph):
        own = [m for m in found if ("m", m[0]) in group]
        state = {n for kind, n in group if kind == "f"}
        shared = {f for f in state for m in found if f in m[2] and ("m", m[0]) not in group}
        groups.append((sum(m[1] for m in own), own, state, shared))
    for lines, own, state, shared in sorted(groups, key=lambda g: -g[0]):
        if lines >= 60:
            print(f"\n{lines} lines, {len(own)} members, {len(state)} fields, {len(shared)} shared")
            print("  members: " + ", ".join(m[0] for m in sorted(own, key=lambda m: -m[1])))
            print("  own:     " + ", ".join(sorted(state - shared)))
            print("  shared:  " + ", ".join(sorted(shared)))


def users(argv):
    name = named(argv[0])
    by_user, by_member = collections.defaultdict(set), collections.defaultdict(set)
    for user, to, member, _ in rows("uses.tsv"):
        if to == name and member:
            by_user[user].add(member)
            by_member[member].add(user)
    print(f"{name}: {len(by_member)} members used by {len(by_user)} types")
    print("members by number of users:", sorted(collections.Counter(len(u) for u in by_member.values()).items()))
    for user, members in sorted(by_user.items(), key=lambda u: (-len(u[1]), u[0])):
        print(f"{len(members):4} {user}: {', '.join(sorted(members))}")


def part(type_name):
    if under(namespace(type_name), "CSVM.Mech3.Anim"):
        return "Anim"
    return next((p for p, names in PART_NAMES if re.match(names, short(type_name))), "Scene")


def parts(_):
    of = {t: part(t) for t in TYPES if under(namespace(t), "CSVM.Mech3")}
    for name in PARTS:
        own = [t for t in of if of[t] == name]
        outside = {a for a, b in DEPS if of.get(b) == name and of.get(a) != name}
        print(f"{name}: {len(own)} types, {sum(TYPES[t][1] for t in own)} lines, {len(outside)} types outside use it")
    groups = collections.defaultdict(list)
    for a, b in DEPS:
        if a in of and b in of and PARTS.index(of[b]) > PARTS.index(of[a]):
            groups[of[a], of[b]].append(f"{short(a)}>{short(b)}")
    print(f"{sum(map(len, groups.values()))} references point upward in {' < '.join(PARTS)}")
    for (a, b), names in sorted(groups.items(), key=lambda g: -len(g[1])):
        print(f"{len(names):4} {a} to {b}: {', '.join(sorted(names))}")


if __name__ == "__main__":
    commands = {"cycles": cycles, "upward": upward, "clusters": clusters, "users": users, "parts": parts}
    if len(sys.argv) < 2 or sys.argv[1] not in commands:
        sys.exit(__doc__)
    commands[sys.argv[1]](sys.argv[2:])
