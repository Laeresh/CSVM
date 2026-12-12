# Paints the career chart's sheet, CSVM/data/career_map_chart.jpg.bin, as a printed political map of 1937: flat
# nation colours with a darker band inside their borders, coasts, lakes, the larger rivers, faint relief, a 10 degree
# graticule, a compass rose, a title cartouche and aged paper. Each nation's name is set in Libre Baskerville
# (CSVM/data/librebaskerville.ttf.bin), sized to its nation and laid along an arc fitted to its midline, clear of the
# paper the chart lays over the map (CareerChartPage's notes), of the pins and of the ports' names. HAND holds the
# placements chosen by eye; SPREAD and LABELS mirror MapSheets.Spread and MapSheets.PortLabels (#611 moves both into
# data). The window, size and margin are career_map_ground.json's. The map is painted inside the committed sheet,
# whose paper margin, deckle and mask (career_map_chart.mask.png.bin) stay.
#
# Inputs, public domain Natural Earth, kept out of the repo under <tmp>:
#   <tmp>/ne-vectors/ne_10m_land.geojson, ne_10m_lakes.geojson, ne_10m_rivers_lake_centerlines.geojson
#     (github.com/nvkelso/natural-earth-vector, geojson/)
#   <tmp>/naturalearth/HYP_LR_SR_W.tif, the relief raster (naturalearthdata.com), for the shading alone
# A run takes a few minutes, most of it fitting the names.
#
# Usage: python scripts/PaintCareerChart.py <tmp folder>     e.g. python scripts/PaintCareerChart.py Z:/CSVM/tmp
import json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TMP = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'tmp')
DATA = os.path.join(HERE, 'CSVM', 'data')

W, E, S, N = -179.0, -57.0, 9.0, 55.0
MW, MH, MARGIN = 2060, 1036, 20          # map size in image px (twice the authored 1030 x 518)
SS = 2                                   # supersampling for the painted layers
AX, AY, AS = 18.0, 65.0, 0.5             # authored origin of the map and authored px per image px


def to_px(lon, lat, ss=1):
    return ((lon - W) / (E - W) * MW * ss, (N - lat) / (N - S) * MH * ss)


def rings_of(geom):
    if geom['type'] == 'Polygon':
        yield geom['coordinates']
    elif geom['type'] == 'MultiPolygon':
        yield from geom['coordinates']


def in_window(coords, pad=2.0):
    xs = [c[0] for c in coords]; ys = [c[1] for c in coords]
    return max(xs) >= W - pad and min(xs) <= E + pad and max(ys) >= S - pad and min(ys) <= N + pad


def raster_polys(path, ss, holes=True):
    img = Image.new('L', (MW * ss, MH * ss), 0)
    d = ImageDraw.Draw(img)
    for f in json.load(open(path, encoding='utf-8'))['features']:
        for poly in rings_of(f['geometry']):
            if not in_window(poly[0]):
                continue
            d.polygon([to_px(x, y, ss) for x, y in poly[0]], fill=255)
            if holes:
                for hole in poly[1:]:
                    d.polygon([to_px(x, y, ss) for x, y in hole], fill=0)
    return img


def relax(d, iters):
    # Chamfer distance by repeated 8-neighbour relaxation; d holds 0 at the seeds, big elsewhere.
    for _ in range(iters):
        p = np.pad(d, 1, mode='edge')
        h, w = d.shape
        n = np.minimum.reduce([p[0:h, 1:w + 1] + 1, p[2:h + 2, 1:w + 1] + 1, p[1:h + 1, 0:w] + 1, p[1:h + 1, 2:w + 2] + 1,
                               p[0:h, 0:w] + 1.414, p[0:h, 2:w + 2] + 1.414, p[2:h + 2, 0:w] + 1.414, p[2:h + 2, 2:w + 2] + 1.414])
        nd = np.minimum(d, n)
        if np.array_equal(nd, d):
            break
        d = nd
    return d


def noise(shape, cells, seed):
    rng = np.random.default_rng(seed)
    g = rng.random((cells[1] + 1, cells[0] + 1)).astype(np.float32)
    return np.asarray(Image.fromarray(g).resize((shape[1], shape[0]), Image.BICUBIC), dtype=np.float32)


def fbm(shape, seed, octaves=5, base=6):
    out = np.zeros(shape, np.float32); amp = 1.0; tot = 0.0
    for o in range(octaves):
        c = base * 2 ** o
        out += amp * noise(shape, (c * 2, c), seed + o); tot += amp; amp *= 0.5
    return out / tot


# Name splits: (small line above, main line, small line below).
SPLITS = {
    'Industrial States of America': ('', 'INDUSTRIAL STATES', 'OF AMERICA'),
    'Estados Unidos de Mexico': ('ESTADOS UNIDOS DE', 'MEXICO', ''),
    'Republique de Quebec': ('R\u00c9PUBLIQUE DE', 'QU\u00c9BEC', ''),
    'Northumberland Association (Ontario)': ('', 'NORTHUMBERLAND', 'ASSOCIATION'),
    'Nation of Hollywood - Pacifica Warzone': ('', 'WARZONE', ''),
    'Canal Zone Inc': ('', 'CANAL ZONE INC.', ''),
    'Colorado Free State': ('', 'COLORADO', 'FREE STATE'),
    'Appalachian Territory': ('', 'APPALACHIA', 'TERRITORY'),
}


# Placements chosen by eye: at = centred on the nation's own middle, past the fit test; size = largest type in image
# px; turn = along the nation's long axis; k = a set curvature, in turns of the name's length.
HAND = {
    'Colorado Free State': dict(at=True),
    'Empire State': dict(at=True),
    'Appalachian Territory': dict(at=True),
    'Newfoundland': dict(size=15),
    'Maritime Provinces': dict(at=True, size=15, turn=True),
    'Northumberland Association (Ontario)': dict(at=True, size=14, turn=True),
    'Atlantic Coalition': dict(size=13),
    'Estados Unidos de Mexico': dict(k=1.4),
    'Guatemala': dict(at=True, size=14),
    'El Salvador': dict(at=True, size=12),
}


# Pins nudged apart on the chart in authored px, as MapSheets.Spread draws them.
SPREAD = {'la-push': (2, 8), 'astoria': (0, 12), 'catalina': (8, 24), 'barstow': (14, -6)}
# The chart's port names as MapSheets.PortLabels places them: below a pin, west or east of it, or between pins.
LABELS = [('KAPUAI', ['kapuai'], 'below'), ('NORTHWEST', ['neah-bay'], 'west'), ('LOS ANGELES', ['hollywood', 'catalina'], 'between'),
          ('SKY HAVEN', ['sky-haven'], 'east'), ('MANHATTAN', ['manhattan'], 'below')]


def split_name(name):
    if name in SPLITS:
        return SPLITS[name]
    for sep in (' of ', ' de '):
        if sep in name:
            a, b = name.split(sep, 1)
            return ((a + sep.rstrip()).upper(), b.upper(), '')
    return ('', name.upper(), '')


def spaced(draw, xy, text, font, spacing, fill):
    x, y = xy
    for ch in text:
        draw.text((x, y), ch, font=font, fill=fill)
        x += font.getlength(ch) + spacing


def spaced_len(text, font, spacing):
    return sum(font.getlength(c) for c in text) + spacing * max(0, len(text) - 1)


def label_block(lines, fonts, track, ink):
    """A centred block of (text, font) lines as an RGBA image, letters tracked by `track` of their size."""
    sizes = [(spaced_len(t, f, f.size * track), f.size) for t, f in zip(lines, fonts)]
    w = int(max(s[0] for s in sizes) + 8); h = int(sum(s[1] * 1.12 for s in sizes) + 8)
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    y = 4
    for (t, f), (lw, sz) in zip(zip(lines, fonts), sizes):
        spaced(d, ((w - lw) / 2, y), t, f, f.size * track, ink)
        y += sz * 1.12
    return img


def arc_block(lines, fonts, track, ink, theta, k):
    """Lines laid along concentric arcs through the image centre, each glyph turned to its arc.
    theta: the baseline's direction at the middle, degrees counter-clockwise; k: curvature in 1/px,
    positive arching the name up in the middle (its ends dropping)."""
    heights = [f.size * 1.12 for f in fonts]
    total = sum(heights)
    lens = [spaced_len(t, f, f.size * track) for t, f in zip(lines, fonts)]
    half = int(max(lens) / 2 + total + 20)
    img = Image.new('RGBA', (2 * half, 2 * half), (0, 0, 0, 0))
    th = math.radians(theta)
    t = (math.cos(th), math.sin(th)); up = (-math.sin(th), math.cos(th))   # math frame, y up
    top = total / 2
    for text, f, hgt, L in zip(lines, fonts, heights, lens):
        h = top - hgt / 2; top -= hgt                                       # this line's middle, above the centre
        s = -L / 2
        for ch in text:
            adv = f.getlength(ch)
            sm = s + adv / 2
            if abs(k) < 1e-5:
                px_, py_, rot = t[0] * sm + up[0] * h, t[1] * sm + up[1] * h, theta
            else:
                R = 1.0 / k; rho = R + h; phi = sm / rho
                cxm, cym = -up[0] * R, -up[1] * R
                px_ = cxm + rho * (up[0] * math.cos(phi) + t[0] * math.sin(phi))
                py_ = cym + rho * (up[1] * math.cos(phi) + t[1] * math.sin(phi))
                rot = theta - math.degrees(phi)
            g = Image.new('RGBA', (int(adv + 4), int(f.size * 1.4)), (0, 0, 0, 0))
            ImageDraw.Draw(g).text((g.width / 2, g.height / 2), ch, font=f, fill=ink, anchor='mm')
            g = g.rotate(rot, resample=Image.BICUBIC, expand=True)
            img.alpha_composite(g, (int(round(half + px_ - g.width / 2)), int(round(half - py_ - g.height / 2))))
            s += adv + f.size * track
    return img


def midline_curvature(xs, ys, theta):
    """The curvature of a nation's midline seen along theta: a parabola through its column means."""
    th = math.radians(theta)
    X = xs - xs.mean(); Y = -(ys - ys.mean())
    u = X * math.cos(th) + Y * math.sin(th); v = -X * math.sin(th) + Y * math.cos(th)
    bins = np.linspace(u.min(), u.max(), 13)
    idx = np.digitize(u, bins)
    pts = [(u[idx == b].mean(), v[idx == b].mean()) for b in range(1, 13) if (idx == b).sum() > 20]
    if len(pts) < 4:
        return 0.0
    a = np.polyfit([p[0] for p in pts], [p[1] for p in pts], 2)[0]
    return float(-2 * a)


def main():
    vec = os.path.join(TMP, 'ne-vectors')
    land = raster_polys(os.path.join(vec, 'ne_10m_land.geojson'), SS)
    lakes = raster_polys(os.path.join(vec, 'ne_10m_lakes.geojson'), SS, holes=False)
    land = Image.fromarray(np.minimum(np.asarray(land), 255 - np.asarray(lakes)))
    land2 = np.asarray(land, np.float32) / 255.0                      # 2x coverage
    land1 = np.asarray(land.resize((MW, MH), Image.BOX), np.float32) / 255.0

    # Nations: label image (index + 1) at 1x for placement, painted at 2x.
    nat = json.load(open(os.path.join(DATA, 'career_nations.json'), encoding='utf-8'))['nations']
    names = list(nat.keys())
    lab2 = Image.new('I', (MW * SS, MH * SS), 0); dl = ImageDraw.Draw(lab2)
    for i, n in enumerate(names):
        for ring in nat[n]:
            dl.polygon([to_px(x, y, SS) for x, y in ring], fill=i + 1)
    lab2 = np.asarray(lab2, np.int32)
    lab1 = lab2[::SS, ::SS]

    # Neighbours, for a four-colour-ish greedy palette.
    adj = {i: set() for i in range(len(names))}
    for a, b in ((lab1[:, 1:], lab1[:, :-1]), (lab1[1:, :], lab1[:-1, :])):
        m = (a != b) & (a > 0) & (b > 0)
        for x, y in set(zip(a[m].tolist(), b[m].tolist())):
            adj[x - 1].add(y - 1); adj[y - 1].add(x - 1)
    palette = [(234, 196, 150), (196, 204, 152), (218, 172, 156), (226, 212, 160), (196, 172, 176), (176, 196, 168), (236, 182, 128)]
    order = sorted(range(len(names)), key=lambda i: -len(adj[i]))
    colour = {}
    for i in order:
        used = {colour[j] for j in adj[i] if j in colour}
        free = [c for c in range(len(palette)) if c not in used]
        colour[i] = free[(i * 3) % len(free)] if free else i % len(palette)

    H2, W2 = MH * SS, MW * SS
    # Sea, a shade darker along the coast.
    seed_sea = np.where(land1 > 0.5, 0.0, 1e6).astype(np.float32)
    sea_d = relax(seed_sea, 70)                                        # distance from land, 1x px
    sea_d2 = np.asarray(Image.fromarray(sea_d).resize((W2, H2), Image.BILINEAR))
    sea = np.array([168, 186, 170], np.float32); sea_far = np.array([186, 198, 178], np.float32)
    t = np.clip(sea_d2 / 60.0, 0, 1)[..., None]
    img = sea * (1 - t) + sea_far * t

    # Land: unclaimed paper, then the nations' flat fills with a darker band inside their borders.
    blank = np.array([236, 224, 192], np.float32)
    landc = np.broadcast_to(blank, (H2, W2, 3)).copy()
    pal = np.array([blank] + [palette[colour[i]] for i in range(len(names))], np.float32)
    has = lab2 > 0
    landc[has] = pal[lab2[has]]
    # Inner band: distance to another label or the coast, at 1x.
    edge = np.zeros_like(lab1, bool)
    edge[:, 1:] |= lab1[:, 1:] != lab1[:, :-1]; edge[:, :-1] |= lab1[:, 1:] != lab1[:, :-1]
    edge[1:, :] |= lab1[1:, :] != lab1[:-1, :]; edge[:-1, :] |= lab1[1:, :] != lab1[:-1, :]
    border = edge & (lab1 > 0)
    border_only = np.zeros_like(lab1, bool)  # nation-nation edges only, not coast
    for a, b, sl_a, sl_b in ((lab1[:, 1:], lab1[:, :-1], (slice(None), slice(1, None)), (slice(None), slice(None, -1))),
                             (lab1[1:, :], lab1[:-1, :], (slice(1, None), slice(None)), (slice(None, -1), slice(None)))):
        m = (a != b) & (a > 0) & (b > 0) & (land1[sl_a] > 0.5) & (land1[sl_b] > 0.5)
        border_only[sl_a] |= m; border_only[sl_b] |= m
    in_d = relax(np.where(border | (land1 < 0.5), 0.0, 1e6).astype(np.float32), 200)
    band_d = relax(np.where(border_only, 0.0, 1e6).astype(np.float32), 14)
    band = np.asarray(Image.fromarray(np.clip(1 - band_d / 9.0, 0, 1).astype(np.float32)).resize((W2, H2), Image.BILINEAR))
    band = (band * has)[..., None]
    landc = landc * (1 - 0.22 * band)

    # Relief: a faint high-pass of the shaded raster, so mountains read through the flat colour.
    tif = Image.open(os.path.join(TMP, 'naturalearth', 'HYP_LR_SR_W.tif'))
    px = 45.0
    box = (int((W + 180) * px), int((90 - N) * px), int((E + 180) * px), int((90 - S) * px))
    rel = tif.crop(box).convert('L').resize((W2, H2), Image.BILINEAR)
    r = np.asarray(rel, np.float32); rb = np.asarray(rel.filter(ImageFilter.GaussianBlur(24)), np.float32)
    hp = np.clip((r - rb) / 60.0, -1, 1)[..., None]
    landc = landc * (1 + 0.22 * hp)

    cov = land2[..., None]
    img = img * (1 - cov) + landc * cov

    # Rivers, the larger ones only.
    riv = Image.new('L', (W2, H2), 0); dr = ImageDraw.Draw(riv)
    for f in json.load(open(os.path.join(vec, 'ne_10m_rivers_lake_centerlines.geojson'), encoding='utf-8'))['features']:
        rank = f['properties'].get('scalerank', 10)
        if rank > 7 or f['properties'].get('featurecla', '').startswith('Lake'):
            continue
        g = f['geometry']; lines = g['coordinates'] if g['type'] == 'MultiLineString' else [g['coordinates']]
        for ln in lines:
            if len(ln) > 1 and in_window(ln):
                dr.line([to_px(x, y, SS) for x, y in ln], fill=int(255 * (1.0 if rank <= 4 else 0.6)), width=3 if rank <= 4 else 2)
    ra = (np.asarray(riv, np.float32) / 255.0 * 0.55)[..., None]
    img = img * (1 - ra) + np.array([110, 140, 140], np.float32) * ra

    # Coast and borders as ink lines.
    coast = np.asarray(Image.fromarray((land2 * 255).astype(np.uint8)).filter(ImageFilter.FIND_EDGES), np.float32) / 255.0
    coast = np.clip(coast * 1.6, 0, 1)[..., None] * 0.75
    img = img * (1 - coast) + np.array([70, 74, 66], np.float32) * coast
    bl = np.asarray(Image.fromarray((border_only * 255).astype(np.uint8)).resize((W2, H2), Image.BILINEAR)
                    .filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255.0
    bl = np.clip(bl * 2.2, 0, 1)[..., None] * 0.7
    img = img * (1 - bl) + np.array([92, 64, 48], np.float32) * bl

    # Graticule every 10 degrees.
    gr = Image.new('L', (W2, H2), 0); dg = ImageDraw.Draw(gr)
    for lon in range(-170, -56, 10):
        x = to_px(lon, 0, SS)[0]; dg.line([(x, 0), (x, H2)], fill=255, width=2)
    for lat in range(10, 56, 10):
        y = to_px(0, lat, SS)[1]; dg.line([(0, y), (W2, y)], fill=255, width=2)
    ga = (np.asarray(gr, np.float32) / 255.0 * 0.16)[..., None]
    img = img * (1 - ga) + np.array([90, 70, 50], np.float32) * ga

    out = Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).resize((MW, MH), Image.LANCZOS)

    # Names, placed where the game lays no paper, pin or port name.
    blocked = Image.new('L', (MW, MH), 0); db = ImageDraw.Draw(blocked)
    furniture = [(28, 72, 197, 92), (28, 172, 190, 100), (400, 442, 190, 140), (22, 278, 200, 130), (755, 363, 160, 230),
                 (930, 381, 125, 200)]
    for x, y, w, h in furniture:
        db.rectangle([(x - AX) / AS - 8, (y - AY) / AS - 8, (x + w - AX) / AS + 8, (y + h - AY) / AS + 8], fill=255)
    ports = json.load(open(os.path.join(DATA, 'career_ports.json'), encoding='utf-8'))['ports']
    pins = {}
    for p in ports:
        x, y = to_px(p['lon'], p['lat']); sx, sy = SPREAD.get(p['id'], (0, 0)); x += sx / AS; y += sy / AS; db.ellipse([x - 26, y - 34, x + 26, y + 18], fill=255)
        pins[p['id']] = (x, y)
    for text, ids, place in LABELS:
        pts = [pins[i] for i in ids]; cx = sum(p[0] for p in pts) / len(pts); cy = sum(p[1] for p in pts) / len(pts)
        w = len(text) * 0.6 * 30 / 2 + 16                                   # half the label's ink, caption size in image px
        if place == 'west':
            db.rectangle([cx - 20 - 2 * w, cy - 22, cx - 4, cy + 22], fill=255)
        elif place == 'east':
            db.rectangle([cx + 4, cy - 22, cx + 20 + 2 * w, cy + 22], fill=255)
        elif place == 'between':
            db.rectangle([cx - w, cy - 22, cx + w, cy + 22], fill=255)
        else:
            by = max(p[1] for p in pts); db.rectangle([cx - w, by + 4, cx + w, by + 44], fill=255)
    blocked = np.asarray(blocked) > 0

    serif = os.path.join(DATA, 'librebaskerville.ttf.bin')
    ink = (62, 42, 30, 230)
    names_layer = Image.new('RGBA', (MW, MH), (0, 0, 0, 0))
    taken = np.zeros((MH, MW), bool)
    areas = {i: int(((lab1 == i + 1) & (land1 > 0.5)).sum()) for i in range(len(names))}
    for i in sorted(range(len(names)), key=lambda k: -areas[k]):
        name = names[i]
        mask = (lab1 == i + 1) & (land1 > 0.5)
        if mask.sum() < 3:
            continue
        ok = mask & (in_d >= 3) & ~blocked & ~taken
        ys, xs = np.nonzero(mask)
        cov_ = np.cov(np.vstack([xs, ys])) if len(xs) > 2 else np.eye(2)
        ev, evec = np.linalg.eigh(cov_)
        major = evec[:, 1]; elong = math.sqrt(ev[1] / max(ev[0], 1e-6))
        ang = -math.degrees(math.atan2(major[1], major[0]))
        ang = (ang + 90) % 180 - 90
        lim = 90 if elong > 2.2 else 60
        angles = [0.0] if elong < 1.35 else [max(-lim, min(lim, ang)), max(-30, min(30, ang)), 0.0]
        curv = {a: midline_curvature(xs.astype(np.float64), ys.astype(np.float64), a) for a in angles}
        dd = np.where(ok, in_d, 0)
        # Candidates: the deeper half of the nation on a coarse grid, deepest first.
        gy, gx = np.mgrid[0:MH:9, 0:MW:9]
        dg_ = dd[gy, gx]; sel = dg_ >= 0.35 * max(1.0, dd.max())
        order_ = np.argsort(-dg_[sel])
        cands = list(zip(gx[sel][order_].tolist(), gy[sel][order_].tolist()))[:160]
        if not cands:
            cands = [(int(xs.mean()), int(ys.mean()))]
        pre, mid, post = split_name(name)
        words = mid.split(' ')
        # Each layout is (text, small) lines: the prefix and suffix small, the main name on one line or two.
        layouts = [[(pre, True), (mid, False), (post, True)]]
        if len(words) > 1:
            k = min(range(1, len(words)), key=lambda k: abs(len(' '.join(words[:k])) - len(' '.join(words[k:]))))
            layouts.append([(pre, True), (' '.join(words[:k]), False), (' '.join(words[k:]), False), (post, True)])
        best = None
        hand = HAND.get(name, {})
        bend = hand.get('bend', 1.0)
        size = min(hand.get('size', 92), max(18, math.sqrt(areas[i]) * 0.32))
        if hand.get('at'):
            # Centred on the nation's middle, straight unless turned, shrunk until it stays inside the nation.
            a = max(-90, min(90, ang)) if hand.get('turn') else 0.0
            P = 800
            inside = np.pad(np.asarray(Image.fromarray(mask.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(7))) > 0, P)
            mx, my = int(xs.mean()), int(ys.mean())
            while best is None:
                fs = {False: ImageFont.truetype(serif, int(round(size))), True: ImageFont.truetype(serif, max(10, int(round(size * 0.42))))}
                texts = [t for t, s in layouts[0] if t]; fonts = [fs[s] for t, s in layouts[0] if t]
                rot = arc_block(texts, fonts, 0.18, ink, a, 0.0)
                x0, y0 = mx - rot.width // 2, my - rot.height // 2
                al = np.asarray(rot)[..., 3] > 40
                win = inside[y0 + P:y0 + P + al.shape[0], x0 + P:x0 + P + al.shape[1]]
                if (al & ~win).sum() <= 0.04 * al.sum() or size <= 11:
                    best = (rot, x0, y0)
                size *= 0.92
        while size >= 15 and best is None:
            fs = {False: ImageFont.truetype(serif, int(round(size))), True: ImageFont.truetype(serif, max(11, int(round(size * 0.42))))}
            track = 0.18
            tries = []
            for lay in layouts:
                texts = [t for t, s in lay if t]; fonts = [fs[s] for t, s in lay if t]
                longest = max(spaced_len(t, f, f.size * track) for t, f in zip(texts, fonts))
                for a in angles:
                    kf = max(-1.1 * bend / longest, min(1.1 * bend / longest, curv[a] * bend))   # ~63 degrees of arc, times bend
                    ks = [hand['k'] / longest] if 'k' in hand else [kf, kf / 2, 0.0]
                    for k in dict.fromkeys(ks):
                        tries.append((texts, fonts, a, k))
            for texts, fonts, a, k in tries:
                rot = arc_block(texts, fonts, track, ink, a, k)
                al = np.asarray(rot)[..., 3] > 40
                h, w = al.shape
                for cx, cy in cands:
                    x0, y0 = cx - w // 2, cy - h // 2
                    if x0 < 0 or y0 < 0 or x0 + w > MW or y0 + h > MH:
                        continue
                    win_ok = ok[y0:y0 + h, x0:x0 + w] | (~mask[y0:y0 + h, x0:x0 + w] & ~blocked[y0:y0 + h, x0:x0 + w] & (land1[y0:y0 + h, x0:x0 + w] < 0.5) & (mask.sum() < 4000))
                    if (al & ~win_ok).sum() <= 0.01 * al.sum():
                        best = (rot, x0, y0); break
                if best:
                    break
            size *= 0.9
        if best is None:
            # Too small for its name inside: a small level label at or beside its middle, clear of names placed.
            mx, my = int(xs.mean()), int(ys.mean())
            spots = [(mx + dx, my + dy) for dy in (0, 14, -14, 28, -28, 42, -42, 56, -56) for dx in (0, 30, -30, 60, -60, 100, -100)]
            for fsz in [s for s in (20, 17, 15, 13, 11) if s <= hand.get('size', 99)]:
                rot = label_block([mid], [ImageFont.truetype(serif, fsz)], 0.12, ink)
                al = np.asarray(rot)[..., 3] > 0
                for sx, sy in spots:
                    x0, y0 = sx - rot.width // 2, sy - rot.height // 2
                    if x0 >= 0 and y0 >= 0 and x0 + rot.width <= MW and y0 + rot.height <= MH \
                            and not (al & (taken | blocked)[y0:y0 + rot.height, x0:x0 + rot.width]).any():
                        best = (rot, x0, y0)
                        break
                if best:
                    break
            if best is None:
                print('  under the game\'s paper, no label:', name)
                continue
        rot, x0, y0 = best
        names_layer.alpha_composite(rot, (max(0, x0), max(0, y0)))
        # The name's ink grown by ~10 px, so the next name keeps clear of it.
        al = np.asarray(Image.fromarray((np.asarray(rot)[..., 3] > 0).astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(21))) > 0
        hh, ww = al.shape
        taken[max(0, y0):y0 + hh, max(0, x0):x0 + ww] |= al[:MH - max(0, y0), :MW - max(0, x0)]

    # Title cartouche and compass rose on the open Pacific.
    d = ImageDraw.Draw(names_layer)
    tf = ImageFont.truetype(serif, 28); sf = ImageFont.truetype(serif, 13)
    cx, cy = to_px(-143.5, 12.6)
    blk = label_block(['THE NATIONS OF', 'NORTH AMERICA', 'POLITICAL BOUNDARIES, 1937'], [sf, tf, sf], 0.14, ink)
    fill = (236, 224, 192, 255)
    d.rectangle([cx - blk.width / 2 - 10, cy - blk.height / 2 - 6, cx + blk.width / 2 + 10, cy + blk.height / 2 + 6], fill=fill, outline=ink, width=2)
    d.rectangle([cx - blk.width / 2 - 5, cy - blk.height / 2 - 1, cx + blk.width / 2 + 5, cy + blk.height / 2 + 1], outline=ink, width=1)
    names_layer.alpha_composite(blk, (int(cx - blk.width / 2), int(cy - blk.height / 2)))
    rx, ry = to_px(-145, 33)
    for k in range(8):
        a = math.radians(k * 45); r_ = 70 if k % 2 == 0 else 38
        tip = (rx + r_ * math.sin(a), ry - r_ * math.cos(a))
        l_ = (rx + 9 * math.sin(a - math.pi / 2), ry - 9 * math.cos(a - math.pi / 2))
        r2 = (rx + 9 * math.sin(a + math.pi / 2), ry - 9 * math.cos(a + math.pi / 2))
        d.polygon([(rx, ry), l_, tip], fill=ink); d.polygon([(rx, ry), r2, tip], outline=ink, fill=fill)
    d.ellipse([rx - 48, ry - 48, rx + 48, ry + 48], outline=ink, width=2)
    nf = ImageFont.truetype(serif, 24); d.text((rx, ry - 92), 'N', font=nf, fill=ink, anchor='mm')

    out = out.convert('RGBA'); out.alpha_composite(names_layer); out = out.convert('RGB')

    # Ageing: stains, grain and a darker rim.
    a = np.asarray(out, np.float32)
    grain = np.random.default_rng(7).normal(0, 1, (MH, MW)).astype(np.float32)[..., None]
    st = fbm((MH, MW), 11)[..., None]
    yy, xx = np.mgrid[0:MH, 0:MW].astype(np.float32)
    rim = np.clip(np.minimum.reduce([xx, yy, MW - xx, MH - yy]) / 120.0, 0, 1)[..., None]
    a = a * (0.86 + 0.16 * st) * (0.9 + 0.1 * rim) + np.array([12, 6, -6], np.float32) * (1 - st) + grain * 3
    out = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))

    # Onto the existing sheet: its paper margin and deckle stay, the map goes inside a double neatline.
    sheet = Image.open(os.path.join(DATA, 'career_map_chart.jpg.bin')).convert('RGB')
    sheet.paste(out, (MARGIN, MARGIN))
    ds = ImageDraw.Draw(sheet); nl = (62, 42, 30)
    ds.rectangle([MARGIN, MARGIN, MARGIN + MW - 1, MARGIN + MH - 1], outline=nl, width=3)
    ds.rectangle([MARGIN + 6, MARGIN + 6, MARGIN + MW - 7, MARGIN + MH - 7], outline=nl, width=1)
    sheet.save(os.path.join(DATA, 'career_map_chart.jpg.bin'), 'JPEG', quality=88)


if __name__ == '__main__':
    main()
