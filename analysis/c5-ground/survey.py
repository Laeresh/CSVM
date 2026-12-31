"""C5 ground survey for PLAN-c5-ground items A1 and A2 (issue #357).

Measures how C5's painted `cblock` ground relates to the building sets that stand on it:

- per template, each building decoration's top-down triangles mapped into texture UV through the
  template ground quad's own affine XZ->UV, the way `Clutter.ParseTemplate` projects a
  decoration's origin (`CSVM/src/Mech3/Scene/Clutter.cs`), rasterised at texel scale;
- the streets of each paint as UV geometry: building-free corridors of every set standing on the
  paint, narrowed to the kerb-to-kerb band the paint draws (`find_streets`);
- the combinations table: per visible paint and standing building set, the built share of the
  block area (everything off the streets), the painted structure the buildings leave uncovered,
  the free floor's luma and the widest free spot, all per 256 m tile;
- the eight-frame test: the luma inside a template's own footprints under each of the eight
  axis-aligned texture frames;
- the world census: every `cblock` polygon reached from `world1` (each node once, nearest LOD,
  the template subtrees left out), its area, `no_clutter` flag (`unk3`), UV frame, metres per
  repeat and UV phase, and the exact coplanar overlap of every overlay polygon (`cblock1/2/3/7`)
  with every base polygon (`cblock4/5/6`), clipped triangle against triangle, no bounding boxes;
- the area per combination of visible paint and building set, and the flagged ground with no
  base beneath it (no buildings) per paint, with its luma and where it lies.

extracted/ is git-ignored, so a worktree has none: CSVM_DATA_ROOT names the checkout that does,
defaulting to this one. Embeds no game data and writes nothing by default. --overlays writes a
street plot per paint, which holds original pixels, so it refuses a directory inside the repo.

--chapter C2 reads C2's residential `resblock` templates instead (PLAN-c2-suburbs B11, see
FINDINGS.md's C2 part): `select` rebinds the module's per-chapter names (templates, paints, tile size).
A C2 paint repeats every 128 m, so its metres per line differ from C5's 256 m.

    set CSVM_DATA_ROOT=Z:\\CSVM
    py -I analysis/c5-ground/survey.py [--chapter C5|C2] [--overlays <dir outside the repo>]
"""
import argparse
import json
import math
import os
import sys
from collections import defaultdict

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(HERE, "..", "city-hulls"))
import census as C  # noqa: E402

E = C.E
OVERLAY = ("cblock1", "cblock2", "cblock3", "cblock7")
BASE = ("cblock4", "cblock5", "cblock6")
# Street geometry is measured on a 1 m lattice over the 256 m tile, whatever the paint's size.
GRID = 256
# A building-free corridor narrower than this is a seam between lots, not a street: the paint
# runs straight across the tile-edge seams (1 to 7 m) with no kerb, band or lamp.
STREET_MIN_M = 10
# Luma at or above which a block texel counts as painted structure (roofs, yards, lit walls).
STRUCTURE_LUMA = 25
# The combinations table's rows: visible paint and the template whose buildings stand there.
COMBOS = [("cblock1", "cblock1"), ("cblock1", "cblock4"), ("cblock2", "cblock2"),
          ("cblock2", "cblock5"), ("cblock3", "cblock3"), ("cblock3", "cblock6"),
          ("cblock7", "cblock7"), ("cblock7", "cblock4"), ("cblock4", "cblock4")]
# The building sets whose corridors define a paint's streets: those standing on it over more than
# 1 km2 in the world census (the base paints: their own and the overlays laid over them). The
# 0.13 km2 of cblock4's set on cblock2 paint and 0.07 km2 of cblock2's under rotated cblock1 are
# left out; they stand across the paint's streets.
STANDING = {"cblock1": ("cblock1", "cblock4"), "cblock2": ("cblock2", "cblock5"),
            "cblock3": ("cblock3", "cblock6"), "cblock7": ("cblock7", "cblock4"),
            "cblock4": ("cblock4", "cblock1", "cblock7"), "cblock5": ("cblock5", "cblock2"),
            "cblock6": ("cblock6", "cblock3")}
CHAPTER = "C5"
# Metres per texture repeat; the templates whose ground quads are the paints; the prefix of every
# paint texture; a template's decorations that are not buildings, by the name export_layout lists
# them under; the paint texture of each template where it is not the template's own name.
TILE_M = 256
TEMPLATES = C.TEMPLATES
PREFIX = "cblock"
POINTS = {"lightpole.flt": "lamps", "w_lightglow.flt": "glows"}
TEX = {}
RESBLOCKS = ["resblock%d" % i for i in range(1, 7)]
C2_TEX = {"resblock3": "resblock_trans1", "resblock4": "resblock_trans2", "resblock5": "resblock_trans3",
          "resblock6": "resblock_trans4"}


def select(chapter):
    """Rebinds the per-chapter names for `chapter`. C2 is its six `resblock` templates, each on a paint
    of its own, every polygon clear: no overlay and no base layer."""
    global CHAPTER, TILE_M, TEMPLATES, PREFIX, POINTS, TEX, OVERLAY, BASE, COMBOS, STANDING
    CHAPTER = chapter.upper()
    if CHAPTER == "C2":
        TILE_M, TEMPLATES, PREFIX = 128, RESBLOCKS, "resblock"
        POINTS = {"palmtree1.flt": "palms"}
        TEX = dict(C2_TEX)
        OVERLAY, BASE = tuple(TEX.get(t, t) for t in RESBLOCKS), ()
        COMBOS = [(t, t) for t in RESBLOCKS]
        STANDING = {t: (t,) for t in RESBLOCKS}
    elif CHAPTER != "C5":
        sys.exit("survey.py reads C5 or C2, not %s" % chapter)


def paint_tex(t):
    """The ground texture of template `t`, the name the world census and the runtime key it by."""
    return TEX.get(t, t)


def template_of(tex):
    return next((t for t, x in TEX.items() if x == tex), tex)


class Chapter(C.Chapter):
    """census.Chapter on CHAPTER: census.py reads C5 only."""

    def __init__(self):
        if CHAPTER == "C5":
            C.Chapter.__init__(self)
            return
        self.nodes, _, _, _ = E.load_chapter(CHAPTER, C.EX)
        self.models = _load("models.json")
        tex = [t.get("name") for t in _load("textures.json")]
        self.mat_tex = []
        for m in _load("materials.json"):
            ti = m.get("Textured", {}).get("texture_index") if "Textured" in m else None
            self.mat_tex.append(tex[ti] if ti is not None else None)
        self.by_name = defaultdict(list)
        for i, n in enumerate(self.nodes):
            self.by_name[n.name.lower()].append(i)


def _load(name):
    with open(os.path.join(C.EX, CHAPTER, "gamez", name), encoding="utf-8") as f:
        return json.load(f)


def tex_png(name):
    """census.tex_png on CHAPTER."""
    if CHAPTER == "C5":
        return C.tex_png(name)
    d = os.path.join(C.EX, CHAPTER, "texture")
    low = {f.lower(): f for f in os.listdir(d)}
    f = low.get(os.path.splitext(name)[0].lower() + ".png")
    return os.path.join(d, f) if f else None


def zrd_blocks():
    """census.zrd_blocks on CHAPTER."""
    if CHAPTER == "C5":
        return C.zrd_blocks()
    with open(os.path.join(C.EX, CHAPTER, "zrdr", "templates.zrd.json"), encoding="utf-8") as f:
        raw = json.load(f)
    blocks = {}
    for b in raw:
        kv = dict(zip(b[0::2], b[1::2]))
        name = kv["node"][0].lower()
        if name in blocks:
            continue
        sub = kv.get("substitute") or []
        tot = sum(w for w, _ in sub)
        blocks[name] = {"substitute": [(w / tot, m.lower()) for w, m in sub] if tot else [],
                        "fade": kv.get("far_fade_range"), "scale": kv.get("scale_range")}
    return blocks, len(raw)


def luma(a):
    return 0.299 * a[..., 0] + 0.587 * a[..., 1] + 0.114 * a[..., 2]


def tex_luma(name):
    return luma(np.asarray(Image.open(tex_png(name)).convert("RGB"), dtype=float))


# ------------------------------------------------------------------------------- templates

def ground_affine(ch, g):
    """The ground quad's own XZ->UV affine, least squares over its first polygon's corners."""
    m = ch.models[g.model_index]
    p = m["polygons"][0]
    a = np.array([[m["vertices"][i]["x"], m["vertices"][i]["z"], 1.0] for i in p["vertex_indices"]])
    u = np.array([[q["u"], q["v"]] for q in p["materials"][0]["uv_coords"]])
    sol = np.linalg.lstsq(a, u, rcond=None)[0]
    return sol, ch.mat_tex[p["materials"][0]["material_index"]]


def template(ch, t):
    """Every building decoration of template `t` as UV triangles, with its origin's UV."""
    root = E.find_template_root(ch.nodes, t)
    g = ch.nodes[E.first_with_mesh(ch.nodes, C._Meshes(ch), root, include_self=True)]
    aff, tex = ground_affine(ch, g)
    blds = []
    for c in g.children:
        n = ch.nodes[c]
        name = n.name.lower()
        if name in POINTS:
            continue
        loc = n.local or E.IDENTITY
        to_uv = lambda p: tuple(np.array([p[0], p[2], 1.0]) @ aff)
        tris = [[to_uv(E._apply(loc, p)) for p in tri[0]] for tri in ch.geometry(c)]
        blds.append({"name": name, "tris": tris, "uv": to_uv(loc[1]), "det": "det" in name})
    return {"tex": tex.lower().replace(".tif", ""), "aff": aff, "blds": blds}


def footprint(blds, w, h):
    """Texel mask of the non-`det` buildings. A building is drawn in the tile its origin falls in,
    and the parts that cross a tile edge again on the opposite side, since the texture repeats."""
    im = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(im)
    shifts = [(i, j) for i in (-1, 0, 1) for j in (-1, 0, 1)]
    for b in blds:
        if b["det"]:
            continue
        ou, ov = math.floor(b["uv"][0]), math.floor(b["uv"][1])
        for tri in b["tris"]:
            for i, j in shifts:
                d.polygon([((u - ou + i) * w, (v - ov + j) * h) for u, v in tri], fill=255)
    return np.asarray(im) > 0


def line_index(fam, w, h, at_uv=False):
    """Per texel, which line of a family it lies on, on a GRID-texel lattice over the tile. Family
    'u' holds the lines u = const (streets running along V), 'v' the lines v = const, '+' the
    diagonals u + v = const and '-' the diagonals u - v = const. With `at_uv` the texel centres of a
    w x h image are looked up on the GRID lattice instead, so any paint size reads one geometry."""
    y, x = np.mgrid[0:h, 0:w]
    if at_uv:
        x = np.floor((x + 0.5) / w * GRID).astype(int)
        y = np.floor((y + 0.5) / h * GRID).astype(int)
    return {"u": x, "v": y, "+": x + y, "-": x - y}[fam] % GRID


def find_streets(lum, built):
    """The paint's streets as UV geometry. A corridor is a run of at least STREET_MIN_M of whole
    lines, wrapping the tile, that no building of any set standing on the paint touches. Its street
    is the run of lines whose mean luma is at least half the corridor's brightest line, taken around
    that line: the kerb-to-kerb band the paint draws (its lamp pools, its kerb lines and the asphalt
    between them), lit or not. Narrower corridors are lot seams with no street painted in them.
    Returns dicts of family, kerb lines (first, last), corridor lines and the centre and half-width
    in the family's UV coordinate."""
    big = np.kron(lum, np.ones((GRID // lum.shape[0], GRID // lum.shape[1])))
    out = []
    for fam, step in (("u", 1.0), ("v", 1.0), ("+", math.sqrt(0.5)), ("-", math.sqrt(0.5))):
        idx = line_index(fam, GRID, GRID)
        cnt = np.bincount(idx.ravel(), None, GRID)
        cov = np.bincount(idx.ravel(), built.ravel(), GRID) / cnt
        mean = np.bincount(idx.ravel(), big.ravel(), GRID) / cnt
        free = cov == 0
        if free.all() or not free.any():
            continue
        start = int(np.argmin(free))  # a covered line, so no run is cut by the wrap
        k = 0
        while k < GRID:
            i = (start + k) % GRID
            if not free[i]:
                k += 1
                continue
            run = []
            while k < GRID and free[(start + k) % GRID]:
                run.append((start + k) % GRID)
                k += 1
            if len(run) * step * TILE_M / GRID < STREET_MIN_M:
                continue
            j = int(np.argmax(mean[run]))
            lo = hi = j
            half = mean[run[j]] / 2
            while lo > 0 and mean[run[lo - 1]] >= half:
                lo -= 1
            while hi < len(run) - 1 and mean[run[hi + 1]] >= half:
                hi += 1
            # A diagonal line k joins texel centres with u + v (or u - v) = (k + 1) / GRID (k / GRID).
            off = 1.0 if fam == "+" else 0.5 if fam in "uv" else 0.0
            centre = ((run[lo] + (hi - lo) / 2.0 + off) / GRID) % 1.0
            out.append({"fam": fam, "kerb": (run[lo], run[hi]), "corridor": (run[0], run[-1]),
                        "centre": centre, "half": (hi - lo + 1) / 2.0 / GRID,
                        "width_m": (hi - lo + 1) * step * TILE_M / GRID,
                        "corridor_m": len(run) * step * TILE_M / GRID,
                        "luma": float(mean[run[lo:hi + 1]].mean())})
    return out


# C2's paint is daylit, so its streets are no lit band: they are runs of whole lines painted grey
# (asphalt and pavement, RGB spread under 18 and luma over 95), and its sparse houses leave many
# building-free lines that are lawn. A line at least PAVED_FULL grey is street; a run of lines at least
# PAVED_PART grey but under PAVED_FULL is a street that ends inside the tile (a T or a court).
PAVED_SPREAD, PAVED_LUMA, PAVED_FULL, PAVED_PART, PAVED_MIN_M = 18, 95, 0.8, 0.45, 5


def find_paved(name, built):
    """The streets of paint `name` as find_streets returns them, from its grey lines (C2). A run of
    partial lines comes back with "partial": True and is no band: it does not cross the tile."""
    a = np.asarray(Image.open(tex_png(name)).convert("RGB"), dtype=float)
    grey = ((a.max(-1) - a.min(-1)) < PAVED_SPREAD) & (luma(a) > PAVED_LUMA)
    big = np.kron(grey, np.ones((GRID // grey.shape[0], GRID // grey.shape[1])))
    lum = np.kron(luma(a), np.ones((GRID // a.shape[0], GRID // a.shape[1])))
    out = []
    for fam in ("u", "v"):
        idx = line_index(fam, GRID, GRID)
        cnt = np.bincount(idx.ravel(), None, GRID)
        share = np.bincount(idx.ravel(), big.ravel(), GRID) / cnt
        mean = np.bincount(idx.ravel(), lum.ravel(), GRID) / cnt
        cov = np.bincount(idx.ravel(), built.ravel(), GRID) / cnt
        for partial, cls in ((False, share >= PAVED_FULL), (True, (share >= PAVED_PART) & (share < PAVED_FULL))):
            if cls.all() or not cls.any():
                continue
            start = int(np.argmin(cls))
            k = 0
            while k < GRID:
                if not cls[(start + k) % GRID]:
                    k += 1
                    continue
                run = []
                while k < GRID and cls[(start + k) % GRID]:
                    run.append((start + k) % GRID)
                    k += 1
                if len(run) * TILE_M / GRID < PAVED_MIN_M:
                    continue
                out.append({"fam": fam, "kerb": (run[0], run[-1]), "corridor": (run[0], run[-1]),
                            "centre": ((run[0] + (len(run) - 1) / 2.0 + 0.5) / GRID) % 1.0,
                            "half": len(run) / 2.0 / GRID, "width_m": len(run) * TILE_M / GRID,
                            "corridor_m": len(run) * TILE_M / GRID, "luma": float(mean[run].mean()),
                            "share": float(share[run].mean()), "built": float(cov[run].max()),
                            "partial": partial})
    return out


def cover(name):
    """Share of a daylit paint's texels by class: grey (paved, as find_paved), sand (warm, red over
    green over blue, spread 25 or more, luma over 110) and green (green over red and blue); the rest
    is shade, roofs and anything else."""
    a = np.asarray(Image.open(tex_png(name)).convert("RGB"), dtype=float)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    spread, y = a.max(-1) - a.min(-1), luma(a)
    grey = (spread < PAVED_SPREAD) & (y > PAVED_LUMA)
    sand = ~grey & (r >= g) & (g > b) & (spread >= 25) & (y > 110)
    green = ~grey & ~sand & (g > r) & (g > b)
    return {"grey": float(grey.mean()), "sand": float(sand.mean()), "green": float(green.mean()),
            "other": float((~grey & ~sand & ~green).mean())}


def streets_of(tex, lum, built):
    """The banded streets of a paint: C5's lit bands, C2's grey lines crossing the whole tile."""
    if CHAPTER == "C2":
        return [s for s in find_paved(tex, built) if not s["partial"]]
    return find_streets(lum, built)


def street_mask(streets, w, h):
    """The kerb-to-kerb bands of `streets` on a w x h texel grid."""
    m = np.zeros((h, w), bool)
    for s in streets:
        idx = line_index(s["fam"], w, h, at_uv=True)
        a, b = s["kerb"]
        m |= ((idx - a) % GRID) <= ((b - a) % GRID)
    return m


def floor_stats(lum, built, street):
    """Per-tile numbers of one paint under one building mask (None for no buildings)."""
    h, w = lum.shape
    mpt = TILE_M / w
    blk = ~street
    m = built if built is not None else np.zeros_like(blk)
    free = blk & ~m
    paint = blk & (lum >= STRUCTURE_LUMA)
    dt = ndimage.distance_transform_edt(np.tile(free, (3, 3)))[h:2 * h, w:2 * w] * mpt
    return {
        "street_share": float(1 - blk.mean()), "street_luma": float(lum[~blk].mean()),
        "built": float((m & blk).sum() / blk.sum()),
        "uncovered": float((paint & ~m).sum() / max(1, paint.sum())),
        "free_mean": float(lum[free].mean()), "free_median": float(np.median(lum[free])),
        "free_dark": float((free & (lum <= 5)).sum() / free.sum()),
        "widest_m": float(2 * dt.max()),
    }


def eight_frames(lum, m):
    """Mean luma inside the footprint mask under each of the eight axis-aligned frames."""
    out = []
    for k in range(4):
        for flip in (False, True):
            mm = np.rot90(m, k)
            mm = mm[:, ::-1] if flip else mm
            out.append(float(lum[mm].mean()))
    return out


# ------------------------------------------------------------------------------- the world

def tris_of(p):
    vi = p["vertex_indices"]
    if (p.get("flags") or {}).get("tri_strip"):
        return [(i, i + 1, i + 2) for i in range(len(vi) - 2)]
    return [(0, i, i + 1) for i in range(1, len(vi) - 1)]


def frame(j):
    """`j` maps dXZ to dUV; names the world axis +U and +V run along, or 'off'."""
    out = []
    for vec in np.linalg.inv(j):
        a = math.degrees(math.atan2(vec[1], vec[0])) % 360
        k = round(a / 90) % 4
        if abs(((a - k * 90) + 180) % 360 - 180) > 5:
            return "off"
        out.append(["+X", "+Z", "-X", "-Z"][k])
    return "U%s V%s" % tuple(out)


def world_polys(ch):
    """One record per `cblock` polygon instance reached from world1."""
    wi = next(i for i, n in enumerate(ch.nodes) if n.kind == "World" and n.name.lower() == "world1")
    xf = E.build_transform_cache(ch.nodes, wi)
    skip = set()
    for t in TEMPLATES:
        stack = [E.find_template_root(ch.nodes, t)]
        while stack:
            k = stack.pop()
            skip.add(k)
            stack += ch.nodes[k].children
    out = []
    for idx, x in xf.items():
        n = ch.nodes[idx]
        if idx in skip or not ch.has_mesh(idx):
            continue
        m = ch.models[n.model_index]
        vs = [E._apply(x, (v["x"], v["y"], v["z"])) for v in m["vertices"]]
        for pi, p in enumerate(m["polygons"]):
            ms = p.get("materials") or []
            tex = ch.mat_tex[ms[0]["material_index"]] if ms else None
            if not tex or not tex.lower().startswith(PREFIX) or len(p["vertex_indices"]) < 3:
                continue
            vi, uv = p["vertex_indices"], ms[0]["uv_coords"]
            tris, fr = [], None
            for a, b, c in tris_of(p):
                pa, pb, pc = vs[vi[a]], vs[vi[b]], vs[vi[c]]
                xz = [(pa[0], pa[2]), (pb[0], pb[2]), (pc[0], pc[2])]
                ys = (pa[1], pb[1], pc[1])
                uvs = [(uv[k]["u"], uv[k]["v"]) for k in (a, b, c)]
                tris.append((xz, uvs, ys))
                area = abs(_cross(xz))
                if fr is None and area > 2:
                    d = np.array([[xz[1][0] - xz[0][0], xz[1][1] - xz[0][1]],
                                  [xz[2][0] - xz[0][0], xz[2][1] - xz[0][1]]])
                    du = np.array([[uvs[1][0] - uvs[0][0], uvs[1][1] - uvs[0][1]],
                                   [uvs[2][0] - uvs[0][0], uvs[2][1] - uvs[0][1]]])
                    j = np.linalg.solve(d, du)
                    # World X and Z where U and V are whole numbers, in metres modulo 256.
                    period = 1 / math.sqrt(abs(np.linalg.det(j)))
                    fr = (frame(j), round(period), xz[0][0] - uvs[0][0] * period,
                          xz[0][1] - uvs[0][1] * period)
            out.append({"node": idx, "poly": pi, "tex": tex.lower().replace(".tif", ""),
                        "flag": bool((p.get("flags") or {}).get("unk3")), "tris": tris,
                        "area": sum(abs(_cross(t[0])) for t in tris) / 2, "frame": fr,
                        "y": round(sum(t[2][0] for t in tris) / len(tris), 2)})
    return out


def carries_mesh(ch, idx):
    """Whether a node or one below it draws a mesh, the nearest LOD only (CityGround.CarriesMesh)."""
    n = ch.nodes[idx]
    if n.kind in ("Lod", "LoD") and n.lod_range_min != 0.0:
        return False
    return bool(ch.has_mesh(idx)) or any(carries_mesh(ch, c) for c in n.children if 0 <= c < len(ch.nodes))


def stamps(ch, polys, T):
    """Per texture: polygons, area, the building lots stamped on its clear triangles and the polygons
    whose node carries modelled children. A lot stamps where a triangle's UV holds its origin plus a
    whole repeat (Clutter.PlaceOnTriangle)."""
    origins = {paint_tex(t): [b["uv"] for b in T[t]["blds"] if not b["det"]] for t in T}
    out = defaultdict(lambda: {"polys": 0, "area": 0.0, "stamped": 0, "built": 0})
    for p in polys:
        row = out[p["tex"]]
        row["polys"] += 1
        row["area"] += p["area"]
        row["built"] += any(carries_mesh(ch, c) for c in ch.nodes[p["node"]].children if 0 <= c < len(ch.nodes))
        if p["flag"]:
            continue
        for _, uvs, _ in p["tris"]:
            t = _ccw(uvs)
            if abs(_cross(t)) < 1e-12:
                continue
            us, vs = [q[0] for q in t], [q[1] for q in t]
            for ou, ov in origins.get(p["tex"], []):
                fu, fv = ou % 1.0, ov % 1.0
                for i in range(math.floor(min(us) - fu), math.ceil(max(us) - fu) + 1):
                    for j in range(math.floor(min(vs) - fv), math.ceil(max(vs) - fv) + 1):
                        q = (fu + i, fv + j)
                        if all(_cross([t[k], t[(k + 1) % 3], q]) >= 0 for k in range(3)):
                            row["stamped"] += 1
    return out


def _cross(t):
    (ax, az), (bx, bz), (cx, cz) = t
    return (bx - ax) * (cz - az) - (cx - ax) * (bz - az)


def _ccw(t):
    return t if _cross(t) > 0 else [t[0], t[2], t[1]]


def half(poly, a, b, left):
    """The part of a convex polygon on one side of the line a->b (left = counter-clockwise side)."""
    side = lambda p: ((b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0])) * (1 if left else -1)
    out = []
    for k in range(len(poly)):
        cur, prv = poly[k], poly[k - 1]
        sc, sp = side(cur), side(prv)
        if (sc >= 0) != (sp >= 0):
            t = sp / (sp - sc)
            out.append((prv[0] + t * (cur[0] - prv[0]), prv[1] + t * (cur[1] - prv[1])))
        if sc >= 0:
            out.append(cur)
    return out if len(out) >= 3 and poly_area(out) > 1e-6 else []


def split(piece, tri):
    """Splits a convex piece by a counter-clockwise triangle: (the parts outside, the part inside)."""
    outside, rest = [], piece
    for k in range(3):
        a, b = tri[k], tri[(k + 1) % 3]
        o = half(rest, a, b, left=False)
        if o:
            outside.append(o)
        rest = half(rest, a, b, left=True)
        if not rest:
            break
    return outside, rest


def poly_area(p):
    return abs(sum(p[i][0] * p[i - 1][1] - p[i - 1][0] * p[i][1] for i in range(len(p)))) / 2


def arrangement(polys, cell=256.0):
    """Exact planar arrangement of every coplanar `cblock` triangle: each region of the ground
    once, with the set of polygons stacked on it. A region is counted at the lowest-numbered
    triangle that covers it and labelled with every higher one that covers it too. Only polygons
    at the same height (to 1 cm) stack. Returns {frozenset(polygon ids): area}."""
    tris = []
    for pi, p in enumerate(polys):
        for xz, _, _ in p["tris"]:
            if abs(_cross(xz)) > 1e-6:
                tris.append((pi, _ccw(xz), p["y"]))
    grid = defaultdict(set)
    box = []
    for ti, (_, t, _) in enumerate(tris):
        xs, zs = [q[0] for q in t], [q[1] for q in t]
        box.append((min(xs), min(zs), max(xs), max(zs)))
        for gx in range(math.floor(min(xs) / cell), math.floor(max(xs) / cell) + 1):
            for gz in range(math.floor(min(zs) / cell), math.floor(max(zs) / cell) + 1):
                grid[gx, gz].add(ti)
    near = defaultdict(set)
    for members in grid.values():
        for a in members:
            near[a] |= members
    regions = defaultdict(float)
    for i, (pi, ti, yi) in enumerate(tris):
        pieces = [(ti, frozenset([pi]))]
        bi = box[i]
        for j in sorted(near[i] - {i}):
            pj, tj, yj = tris[j]
            bj = box[j]
            if yj != yi or bj[0] >= bi[2] or bi[0] >= bj[2] or bj[1] >= bi[3] or bi[1] >= bj[3]:
                continue
            nxt = []
            for piece, labels in pieces:
                outside, inside = split(piece, tj)
                nxt += [(o, labels) for o in outside]
                if inside and j > i:
                    nxt.append((inside, labels | {pj}))
            pieces = nxt
        for piece, labels in pieces:
            regions[labels] += poly_area(piece)
    return regions


def stack_kind(polys, labels):
    """(visible paint, building sets) of a region. A flagged polygon draws on top of the
    coplanar ones it covers, and only unflagged polygons decorate (docs/org/clutter.md,
    `no_clutter`). Two unflagged paints of different textures tie, written `a/b`."""
    flagged = sorted({polys[i]["tex"] for i in labels if polys[i]["flag"]})
    clear = sorted({polys[i]["tex"] for i in labels if not polys[i]["flag"]})
    visible = "|".join(flagged) if flagged else "/".join(clear)
    return visible, tuple(clear)


def clusters(polys, weight, gap=1.0):
    """Groups polygons whose XZ bounds touch, to say roughly where a set of polygons lies;
    `weight` maps each polygon to the area it contributes."""
    boxes = []
    for i, a in weight.items():
        xs = [q[0] for t in polys[i]["tris"] for q in t[0]]
        zs = [q[1] for t in polys[i]["tris"] for q in t[0]]
        boxes.append([min(xs), min(zs), max(xs), max(zs), a, 1])
    merged = True
    while merged:
        merged = False
        for a in range(len(boxes)):
            for b in range(a + 1, len(boxes)):
                p, q = boxes[a], boxes[b]
                if p[0] - gap <= q[2] and q[0] - gap <= p[2] and p[1] - gap <= q[3] and q[1] - gap <= p[3]:
                    boxes[a] = [min(p[0], q[0]), min(p[1], q[1]), max(p[2], q[2]), max(p[3], q[3]),
                                p[4] + q[4], p[5] + q[5]]
                    del boxes[b]
                    merged = True
                    break
            if merged:
                break
    return sorted(boxes, key=lambda b: -b[4])


def uv_cover(polys, idxs, w, h):
    """How many times each texel of the tile is laid on the ground by the given polygons, from
    their UV triangles wrapped into the tile. Per-tile statistics weight every texel alike; this
    weights them as the polygons actually show them."""
    acc = np.zeros((h, w))
    for i in idxs:
        for _, uvs, _ in polys[i]["tris"]:
            us, vs = [q[0] for q in uvs], [q[1] for q in uvs]
            for cu in range(math.floor(min(us)), math.ceil(max(us))):
                for cv in range(math.floor(min(vs)), math.ceil(max(vs))):
                    im = Image.new("L", (w, h), 0)
                    ImageDraw.Draw(im).polygon([((u - cu) * w, (v - cv) * h) for u, v in uvs], fill=1)
                    acc += np.asarray(im)
    return acc


def weighted_floor(lum, street, wgt):
    """Free-floor luma (no buildings) weighted by how often each texel is laid on the ground."""
    wv = wgt * ~street
    order = np.argsort(lum, axis=None)
    cum = np.cumsum(wv.ravel()[order])
    median = lum.ravel()[order][np.searchsorted(cum, cum[-1] / 2)]
    return float((lum * wv).sum() / wv.sum()), float(median), float((wv * (lum <= 5)).sum() / wv.sum())


# ------------------------------------------------------------------------------- report

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--overlays", help="write footprint overlays (original pixels) to this directory")
    ap.add_argument("--chapter", default="C5", help="C5 (default) or C2")
    args = ap.parse_args()
    select(args.chapter)
    if args.overlays and os.path.abspath(args.overlays).lower().startswith(REPO.lower()):
        sys.exit("--overlays must name a directory outside the repo: overlays hold original pixels")

    ch = Chapter()
    T = {t: template(ch, t) for t in TEMPLATES}
    L = {t: tex_luma(T[t]["tex"]) for t in T}

    print("== streets per paint (UV; a family's coordinate is u, v, u + v or u - v; lines on a %d-line "
          "lattice per tile; corridors of at least %d m free of %s)" % (GRID, STREET_MIN_M, "every standing set"))
    ST, SM = {}, {}
    for paint, sets in STANDING.items():
        built = np.zeros((GRID, GRID), bool)
        for s in sets:
            built |= footprint(T[s]["blds"], GRID, GRID)
        ST[paint] = streets_of(T[paint]["tex"], L[paint], built)
        for s in find_paved(T[paint]["tex"], built) if CHAPTER == "C2" else []:
            if s["partial"]:
                print("  %-8s %s = %.4f +- %.4f: a street ending inside the tile, %.1f m wide, %.2f of its "
                      "length grey, luma %.0f, buildings on %.2f of its most covered line" % (
                          paint, s["fam"], s["centre"], s["half"], s["width_m"], s["share"], s["luma"], s["built"]))
        SM[paint] = street_mask(ST[paint], *L[paint].shape[::-1])
        if CHAPTER == "C2":
            print("  %-8s cover of the tile: %s" % (paint, ", ".join(
                "%s %.2f" % kv for kv in cover(T[paint]["tex"]).items())))
        for s in ST[paint]:
            print("  %-8s %s = %.4f +- %.4f (+ k): kerb to kerb %.1f m, mean luma %.0f; building-free corridor "
                  "%.1f m (lines %d..%d, kerbs on %d..%d)" % (
                      paint, {"u": "u", "v": "v", "+": "u+v", "-": "u-v"}[s["fam"]], s["centre"], s["half"],
                      s["width_m"], s["luma"], s["corridor_m"], s["corridor"][0], s["corridor"][1],
                      s["kerb"][0], s["kerb"][1]))
        print("  %-8s street share of the tile %.3f, from sets %s" % (paint, SM[paint].mean(), "+".join(sets)))

    print()
    print("== combinations, per %d m tile (street: the kerb-to-kerb bands above; structure: luma >= %d)"
          % (TILE_M, STRUCTURE_LUMA))
    print("paint    set      street(L)    built uncovered free mean/median dark<=5 widest")
    for paint, bset in COMBOS:
        lum = L[paint]
        h, w = lum.shape
        s = floor_stats(lum, footprint(T[bset]["blds"], w, h), SM[paint])
        print("%-8s %-8s %.2f (L%3.0f)  %.2f  %.2f      %4.1f, %3.0f     %.2f   %3.0f m"
              % (paint, bset, s["street_share"], s["street_luma"], s["built"], s["uncovered"],
                 s["free_mean"], s["free_median"], s["free_dark"], s["widest_m"]))
    for paint in map(template_of, OVERLAY):
        s = floor_stats(L[paint], None, SM[paint])
        print("%-8s none     %.2f (L%3.0f)  0.00  1.00      %4.1f, %3.0f     %.2f   %3.0f m"
              % (paint, s["street_share"], s["street_luma"], s["free_mean"], s["free_median"],
                 s["free_dark"], s["widest_m"]))

    print()
    print("== eight-frame test: mean luma inside a template's own footprints, per frame "
          "(identity first), and the share of its painted structure outside them")
    for t in TEMPLATES:
        lum = L[t]
        m = footprint(T[t]["blds"], *lum.shape[::-1])
        fr = eight_frames(lum, m)
        blk = ~SM[t]
        paint = blk & (lum >= STRUCTURE_LUMA)
        outside = [float((paint & ~np.rot90(m, k)[:, ::-1 if f else 1]).sum() / paint.sum())
                   for k in range(4) for f in (False, True)]
        print("%-8s %s | outside %.2f to %.2f | texture mean %.1f" % (
            t, " ".join("%4.1f" % v for v in fr), min(outside), max(outside), lum.mean()))

    polys = world_polys(ch)
    print()
    print("== world UV-frame census: area per texture and flag, by frame and metres per repeat")
    by = defaultdict(lambda: defaultdict(float))
    for p in polys:
        key = "%s %dm" % p["frame"][:2] if p["frame"] else "degenerate"
        by[p["tex"], p["flag"]][key] += p["area"]
    for k in sorted(by):
        tot = sum(by[k].values())
        print("%-8s %-5s %6.2f km2  %s" % (k[0], k[1], tot / 1e6, ", ".join(
            "%s %.1f%%" % (f, 100 * a / tot) for f, a in sorted(by[k].items(), key=lambda x: -x[1]))))
    phase, origin = defaultdict(float), defaultdict(float)
    for p in polys:
        if p["frame"] and p["frame"][0] == "U+X V+Z" and p["frame"][1] == TILE_M:
            phase[round(p["frame"][2]) % TILE_M, round(p["frame"][3]) % TILE_M] += p["area"]
            origin[round(p["frame"][2] / TILE_M), round(p["frame"][3] / TILE_M)] += p["area"]
    tot = sum(phase.values())
    print("UV phase of the U+X V+Z %d m polygons (world X, Z of a whole UV, mod %d): %s"
          % (TILE_M, TILE_M, ", ".join("(%d, %d) %.2f%%" % (k[0], k[1], 100 * a / tot)
                                        for k, a in sorted(phase.items(), key=lambda x: -x[1])[:6])))
    # A cell hash on raw UV seams wherever two neighbours put UV (0, 0) at different world tiles.
    print("their UV origin (world tile of UV 0, 0): %d distinct, the largest %s" % (
        len(origin), ", ".join("(%d, %d) %.1f%%" % (k[0], k[1], 100 * a / tot)
                               for k, a in sorted(origin.items(), key=lambda x: -x[1])[:4])))
    heights = defaultdict(float)
    for p in polys:
        heights[p["y"]] += p["area"]
    print("heights: %s" % ", ".join("y=%g %.2f km2" % (y, a / 1e6) for y, a in sorted(heights.items())))
    print()
    print("== placements per texture: polygons, whole repeats by area, buildings stamped (a lot whose origin a "
          "clear triangle holds, per whole UV repeat), polygons on a node with modelled children")
    for tex, row in sorted(stamps(ch, polys, T).items()):
        print("  %-16s %3d polygons %7.1f repeats  %5d buildings stamped  %d on a node with modelled children"
              % (tex, row["polys"], row["area"] / TILE_M ** 2, row["stamped"], row["built"]))

    regions = arrangement(polys)
    union = sum(regions.values())
    print()
    print("== ground stacks: %.3f km2 of ground under %.3f km2 of polygons" % (
        union / 1e6, sum(p["area"] for p in polys) / 1e6))
    stacks = defaultdict(float)
    for labels, a in regions.items():
        stacks[tuple(sorted("%s%s" % (polys[i]["tex"], "*" if polys[i]["flag"] else "") for i in labels))] += a
    for k, a in sorted(stacks.items(), key=lambda x: -x[1]):
        print("  %-40s %7.3f km2" % (" + ".join(k), a / 1e6))
    print("  (* = flagged no_clutter; a texture twice is two coplanar polygons of it)")

    rows = defaultdict(float)
    odd = defaultdict(float)
    bare_of = defaultdict(float)
    for labels, a in regions.items():
        vis, sets = stack_kind(polys, labels)
        rows[vis, sets] += a
        for i in labels:
            p = polys[i]
            if not p["flag"] and p["frame"] and p["frame"][:2] != ("U+X V+Z", TILE_M):
                odd[vis, p["tex"], "%s %dm" % p["frame"][:2]] += a
            if not sets:
                bare_of[i] += a
    print()
    print("== area per visible paint and standing building set (exact)")
    for (vis, sets), a in sorted(rows.items(), key=lambda x: (x[0][0], -x[1])):
        print("  %-15s sets %-17s %7.3f km2  %5.2f%%" % (vis, "+".join(sets) or "none", a / 1e6, 100 * a / union))
    print("  decorating polygons laid in another frame than U+X V+Z %d m:" % TILE_M)
    for (vis, tex, fr), a in sorted(odd.items(), key=lambda x: -x[1]):
        print("    under visible %-8s a clear %s at %-14s %6.3f km2" % (vis, tex, fr, a / 1e6))

    print()
    print("== flagged overlay polygons by the share of them that has a decorating layer beneath")
    hist = defaultdict(lambda: [0, 0.0])
    for i, p in enumerate(polys):
        if p["tex"] in OVERLAY and p["flag"]:
            f = 1 - min(1.0, bare_of[i] / p["area"])
            b = "none" if f < 1e-3 else "full" if f > 0.999 else "partial"
            hist[b][0] += 1
            hist[b][1] += p["area"]
    for b, (n, a) in hist.items():
        print("  %-7s %4d polygons %7.3f km2" % (b, n, a / 1e6))

    print()
    print("== bare ground: flagged overlay with no decorating layer beneath it, per paint")
    for paint in OVERLAY:
        # Seam slivers of a few square metres are not bare ground; a bare polygon is mostly bare.
        weight = {i: a for i, a in bare_of.items()
                  if polys[i]["tex"] == paint and polys[i]["flag"] and a > 0.5 * polys[i]["area"]}
        bare = rows.get((paint, ()), 0.0)
        s = floor_stats(L[template_of(paint)], None, SM[template_of(paint)])
        lum = L[template_of(paint)]
        laid = weighted_floor(lum, SM[template_of(paint)], uv_cover(polys, weight, *lum.shape[::-1]))
        print("  %s: %.3f km2, %d polygons hold %.3f km2 of it; free floor per tile L mean %.1f, median %.0f, "
              "dark %.2f, widest %.0f m; as laid L mean %.1f, median %.0f, dark %.2f" % (
                  paint, bare / 1e6, len(weight), sum(weight.values()) / 1e6, s["free_mean"],
                  s["free_median"], s["free_dark"], s["widest_m"], *laid))
        for b in clusters(polys, weight)[:6]:
            print("    x %7.0f..%7.0f  z %7.0f..%7.0f  %6.3f km2 (%d polygons)" % (
                b[0], b[2], b[1], b[3], b[4] / 1e6, b[5]))

    if args.overlays:
        write_overlays(T, ST, args.overlays)


def write_overlays(T, streets, out, px=512):
    """Per paint, two by two tiles at 2 px per metre: the paint brightened (gamma 0.45, x2.2), the
    kerb-to-kerb streets tinted yellow, the first standing set outlined green, the others magenta,
    the tile edges red."""
    os.makedirs(out, exist_ok=True)
    for t, sets in STANDING.items():
        im = Image.open(tex_png(T[t]["tex"])).convert("RGB").resize((px, px), Image.NEAREST)
        a = np.clip((np.asarray(im, dtype=float) / 255.0) ** 0.45 * 2.2, 0, 1)
        st = street_mask(streets[t], px, px)
        a[st] = a[st] * 0.5 + np.array([0.5, 0.45, 0.0])
        for k, s in enumerate(sets):
            m = footprint(T[s]["blds"], px, px)
            a[m & ~ndimage.binary_erosion(m)] = (0, 1, 0) if k == 0 else (1, 0, 1)
        a[0, :] = a[:, 0] = (1, 0, 0)
        Image.fromarray((np.tile(a, (2, 2, 1)) * 255).astype(np.uint8)).save(os.path.join(out, "street_%s.png" % t))
    print("street plots written to %s" % out)


if __name__ == "__main__":
    main()
